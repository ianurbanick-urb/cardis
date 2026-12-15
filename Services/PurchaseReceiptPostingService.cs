using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public record ReceiptResult(bool Success, string? ErrorMessage, string? ReceiptNo);

    /// <summary>
    /// Posts a goods receipt against a purchase order: the physical arrival of the goods,
    /// separate from the vendor's invoice.
    ///
    /// What it does: writes the non-editable Purchase_Receipt_Header / _Line archive, puts the
    /// goods on stock as open Item_Ledger_Entry layers, and advances the order line's BC
    /// tracking fields (Quantity_Received, Qty_Rcd_Not_Invoiced, Amt_Rcd_Not_Invoiced,
    /// Qty_to_Receive, Qty_to_Invoice).
    ///
    /// What it deliberately does not do: touch the GL. The posting of inventory and VAT
    /// against payables happens when the invoice arrives
    /// (<see cref="PurchaseInvoicePostingService"/>), which then skips the stock movement for
    /// any line that came from a receipt.
    ///
    /// Only Type = Item lines whose Item is Item_Type = Inventory are received. Account lines
    /// are invoiced directly, and Model (vehicle) lines keep their own flow.
    /// </summary>
    public class PurchaseReceiptPostingService
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly ICurrentUserService _currentUser;
        private readonly IReservationService _reservations;

        public PurchaseReceiptPostingService(
            CardisDbContext context,
            NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser,
            IReservationService reservations)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
            _reservations = reservations;
        }

        /// <summary>True for a line the receipt flow is responsible for.</summary>
        public static bool IsReceivableType(string? type) => type == "Item";

        /// <summary>What is still outstanding on an order line.</summary>
        public static decimal OutstandingQuantity(PurchaseLine line) =>
            (line.Quantity ?? 0m) - (line.Quantity_Received ?? 0m);

        public Task<ReceiptResult> ReceiveAsync(
            string orderNo,
            DateOnly postingDate,
            string? vendorShipmentNo,
            IReadOnlyDictionary<int, decimal> quantitiesToReceive) =>
            ReservationPosting.RetryOnDeadlockAsync(_context,
                () => ReceiveCoreAsync(orderNo, postingDate, vendorShipmentNo, quantitiesToReceive));

        private async Task<ReceiptResult> ReceiveCoreAsync(
            string orderNo,
            DateOnly postingDate,
            string? vendorShipmentNo,
            IReadOnlyDictionary<int, decimal> quantitiesToReceive)
        {
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.No_ == orderNo);

            if (header == null)
            {
                return new ReceiptResult(false, $"Objednávka '{orderNo}' nebyla nalezena.", null);
            }

            if (PurchaseOrderStatus.IsLocked(header.Status))
            {
                return new ReceiptResult(false,
                    $"Objednávka {orderNo} je ve stavu '{header.Status}' a nelze na ni přijímat zboží.", null);
            }

            // Goods move at a location, so the user has to be allowed to work there.
            if (!_currentUser.IsLocationAllowed(header.Location_Code))
            {
                return new ReceiptResult(false,
                    $"Lokace {header.Location_Code} není mezi vašimi lokacemi, příjem nelze provést.", null);
            }

            var requested = quantitiesToReceive
                .Where(pair => pair.Value != 0m)
                .ToDictionary(pair => pair.Key, pair => pair.Value);

            if (requested.Count == 0)
            {
                return new ReceiptResult(false, "Není zadán žádný řádek k příjmu.", null);
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // UPDLOCK held for the rest of the transaction: two receipts posted against the
                // same order at once would otherwise both read the same Quantity_Received and
                // each receive the full outstanding quantity.
                var lines = await _context.PurchaseLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Purchase_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {"Order"} AND Document_No = {orderNo}")
                    .ToListAsync();

                var receiptLines = new List<PurchaseReceiptLine>();
                var ledgerEntries = new List<(int OrderLineNo, decimal Quantity, ItemLedgerEntry Layer)>();
                var receiptLineNo = 0;

                foreach (var (lineNo, quantity) in requested.OrderBy(pair => pair.Key))
                {
                    var line = lines.FirstOrDefault(l => l.Line_No == lineNo);

                    if (line == null)
                    {
                        return new ReceiptResult(false, $"Řádek {lineNo} na objednávce {orderNo} neexistuje.", null);
                    }

                    // Goods with no goods named: said here, rather than as a part called
                    // '' that could not be found.
                    var missingItem = DocumentLineTypes.MissingItemOn(line.Type, line.No_, lineNo);

                    if (missingItem != null)
                    {
                        return new ReceiptResult(false, missingItem, null);
                    }

                    if (!IsReceivableType(line.Type))
                    {
                        return new ReceiptResult(false,
                            $"Řádek {lineNo} je typu {line.Type} - příjmem se zpracovávají jen řádky typu Item.", null);
                    }

                    var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == line.No_);

                    if (item == null)
                    {
                        return new ReceiptResult(false, $"Řádek {lineNo}: položka '{line.No_}' nebyla nalezena.", null);
                    }

                    if (item.Item_Type != "Inventory")
                    {
                        return new ReceiptResult(false,
                            $"Řádek {lineNo} (Item '{line.No_}'): položka není typu Inventory, příjmem se nezpracovává.", null);
                    }

                    if (string.IsNullOrWhiteSpace(line.Location_Code))
                    {
                        return new ReceiptResult(false,
                            $"Řádek {lineNo} (Item '{line.No_}'): Location Code musí být vyplněný.", null);
                    }

                    if (quantity <= 0m)
                    {
                        return new ReceiptResult(false,
                            $"Řádek {lineNo}: množství k příjmu musí být kladné číslo.", null);
                    }

                    var outstanding = OutstandingQuantity(line);

                    if (quantity > outstanding)
                    {
                        return new ReceiptResult(false,
                            $"Řádek {lineNo} (Item '{line.No_}'): k příjmu zbývá {outstanding}, nelze přijmout {quantity} - " +
                            "nelze přijmout více, než je objednáno.", null);
                    }

                    var unitCost = line.Direct_Unit_Cost ?? 0m;
                    var costAmount = quantity * unitCost;

                    receiptLineNo += 10000;

                    receiptLines.Add(new PurchaseReceiptLine
                    {
                        Line_No = receiptLineNo,
                        Order_No = header.No_,
                        Order_Line_No = line.Line_No,
                        Type = line.Type,
                        No_ = line.No_,
                        Description = line.Description,
                        Unit_of_Measure = line.Unit_of_Measure,
                        Quantity = quantity,
                        Direct_Unit_Cost = unitCost,
                        Location_Code = line.Location_Code,
                        Quantity_Invoiced = 0m
                    });

                    ledgerEntries.Add((line.Line_No, quantity, new ItemLedgerEntry
                    {
                        Entry_Type = "Purchase",
                        Item_No = line.No_!,
                        Location_Code = line.Location_Code!,
                        Document_Line_No = receiptLineNo,
                        Posting_Date = postingDate,
                        Quantity = quantity,
                        Cost_Amount = costAmount,
                        Unit_Cost = unitCost,
                        Remaining_Quantity = quantity,
                        Is_Open = true,
                        Branch_ID = header.Branch_ID
                    }));

                    line.Quantity_Received = (line.Quantity_Received ?? 0m) + quantity;
                    line.Qty_Rcd_Not_Invoiced = (line.Qty_Rcd_Not_Invoiced ?? 0m) + quantity;
                    line.Amt_Rcd_Not_Invoiced = (line.Amt_Rcd_Not_Invoiced ?? 0m) + costAmount;
                    line.Qty_to_Receive = OutstandingQuantity(line);
                    line.Qty_to_Invoice = line.Qty_Rcd_Not_Invoiced;
                }

                // Allocated only once everything above has validated, so a rejected attempt
                // does not burn a receipt number.
                var (receiptNo, numberError) = await _numberSeriesService.GetNextNoAsync(
                    NoSeriesRegisters.PurchaseReceipt, header.Branch_ID, header.Location_Code);

                if (string.IsNullOrEmpty(receiptNo))
                {
                    await transaction.RollbackAsync();
                    return new ReceiptResult(false,
                        numberError ?? "Nepodařilo se přidělit číslo příjmu.", null);
                }

                _context.PurchaseReceiptHeaders.Add(new PurchaseReceiptHeader
                {
                    Receipt_No = receiptNo,
                    Posting_Date = postingDate,
                    Buy_from_Vendor_No = header.Buy_from_Vendor_No,
                    Order_No = header.No_,
                    Vendor_Shipment_No = string.IsNullOrWhiteSpace(vendorShipmentNo) ? null : vendorShipmentNo.Trim(),
                    Location_Code = header.Location_Code,
                    Branch_ID = header.Branch_ID,
                    Posted_At = DateTime.Now,
                    Posted_By = null
                });

                foreach (var receiptLine in receiptLines)
                {
                    receiptLine.Receipt_No = receiptNo;
                    _context.PurchaseReceiptLines.Add(receiptLine);
                }

                foreach (var (_, _, entry) in ledgerEntries)
                {
                    entry.Document_No = receiptNo;
                    entry.Receipt_No = receiptNo;
                    _context.ItemLedgerEntries.Add(entry);
                }

                header.Status = DeriveOrderStatus(lines);

                // The layers need their identity values before a reservation can point at one.
                await _context.SaveChangesAsync();

                await TransferReservationsAsync(header.No_, ledgerEntries);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                // Committed; from here a disagreement between the entries and the cached sums
                // is a fault in the posting path, so the check runs and says so in the log.
                await _reservations.AuditAfterPostingAsync(receiptNo, lines.Select(l => l.No_));

                return new ReceiptResult(true, null, receiptNo);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                if (ReservationPosting.IsDeadlock(ex))
                {
                    // Somebody else was moving the same part. Let the retry decide, rather
                    // than telling the warehouse the receipt failed.
                    throw;
                }

                return new ReceiptResult(false, $"Příjem selhal, transakce byla vrácena zpět: {ex.Message}", null);
            }
        }

        /// <summary>
        /// The goods a sales order was waiting for have arrived. A reservation that named the
        /// purchase order line now names the layer on the shelf, and the link between the two
        /// is kept: the closed purchase-line entry is the parent of the new stock entry, so
        /// the chain still reads back to the order the goods were bought on.
        ///
        /// Oldest promise first, up to what actually arrived. A promise only partly covered
        /// splits - the covered part closes and moves, the rest keeps waiting on the order.
        /// Nothing here runs when the line had no reservations, which is the ordinary receipt.
        /// </summary>
        private async Task TransferReservationsAsync(
            string orderNo,
            List<(int OrderLineNo, decimal Quantity, ItemLedgerEntry Layer)> ledgerEntries)
        {
            var user = _currentUser.UserName;
            var now = DateTime.Now;
            var touched = new List<ReservationEntry>();

            foreach (var (orderLineNo, received, layer) in ledgerEntries)
            {
                var waiting = await _context.ReservationEntries
                    .Where(e => e.Status == ReservationStatus.Open
                                && e.Reservation_Type == ReservationType.PurchaseLine
                                && e.Supply_Document_No == orderNo
                                && e.Supply_Line_No == orderLineNo)
                    .OrderBy(e => e.Entry_No)
                    .ToListAsync();

                if (waiting.Count == 0)
                {
                    continue;
                }

                var remaining = received;

                foreach (var entry in waiting)
                {
                    if (remaining <= 0m)
                    {
                        break;
                    }

                    var moved = Math.Min(entry.Quantity, remaining);
                    var closed = ReservationPosting.CloseOrSplit(_context, entry, moved, user, now);

                    touched.Add(closed);

                    if (entry.Status == ReservationStatus.Open)
                    {
                        touched.Add(entry);
                    }

                    // The closed entry needs its identity value before the new one can name it
                    // as parent.
                    await _context.SaveChangesAsync();

                    touched.Add(ReservationPosting.TransferToLayer(
                        _context, closed, moved, layer.Entry_No, user, now));

                    remaining -= moved;
                }
            }

            if (touched.Count > 0)
            {
                await _context.SaveChangesAsync();
                await ReservationPosting.RecalculateTouchedAsync(_context, touched);
            }
        }

        /// <summary>
        /// Open until something arrives, Received once every receivable line is fully in,
        /// Partially Received in between. Lines that are not received at all (Account, Model)
        /// do not hold the order open.
        /// </summary>
        public static string DeriveOrderStatus(IEnumerable<PurchaseLine> lines)
        {
            var receivable = lines.Where(l => IsReceivableType(l.Type)).ToList();

            if (receivable.Count == 0)
            {
                return PurchaseOrderStatus.Open;
            }

            if (receivable.All(l => OutstandingQuantity(l) <= 0m))
            {
                return PurchaseOrderStatus.Received;
            }

            if (receivable.Any(l => (l.Quantity_Received ?? 0m) > 0m))
            {
                return PurchaseOrderStatus.PartiallyReceived;
            }

            return PurchaseOrderStatus.Open;
        }
    }
}
