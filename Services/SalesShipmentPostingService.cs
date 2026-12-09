using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public record ShipmentResult(bool Success, string? ErrorMessage, string? ShipmentNo);

    /// <summary>
    /// Posts a goods shipment against a sales order: the physical departure of the goods,
    /// separate from the customer's invoice. The mirror image of
    /// <see cref="PurchaseReceiptPostingService"/>.
    ///
    /// What it does: takes the goods off stock FIFO, writes the non-editable
    /// Sales_Shipment_Header / _Line archive with the cost that consumption produced, and
    /// advances the order line's tracking fields (Quantity_Shipped, Qty_Shipped_Not_Invoiced,
    /// Qty_to_Ship, Qty_to_Invoice).
    ///
    /// What it deliberately does not do: touch the GL. Revenue, VAT and COGS are posted when
    /// the invoice is (<see cref="SalesInvoicePostingService"/>), which then takes the cost
    /// from the shipment line instead of consuming stock a second time.
    ///
    /// Only Type = Item lines whose Item is Item_Type = Inventory are shipped. Account and
    /// Service lines are invoiced directly, and Vehicle lines keep their own flow.
    /// </summary>
    public class SalesShipmentPostingService
    {
        private readonly CardisDbContext _context;
        private readonly NumberSeriesService _numberSeriesService;
        private readonly ICurrentUserService _currentUser;

        public SalesShipmentPostingService(
            CardisDbContext context,
            NumberSeriesService numberSeriesService,
            ICurrentUserService currentUser)
        {
            _context = context;
            _numberSeriesService = numberSeriesService;
            _currentUser = currentUser;
        }

        /// <summary>True for a line the shipment flow is responsible for.</summary>
        public static bool IsShippableType(string? type) => type == "Item";

        /// <summary>What is still waiting to go out on an order line.</summary>
        public static decimal OutstandingQuantity(SalesInvoiceLine line) =>
            (line.Quantity ?? 0m) - (line.Quantity_Shipped ?? 0m);

        /// <summary>The line's own location, falling back to the order header's.</summary>
        public static string? LocationOf(SalesInvoiceLine line, SalesInvoiceHeader header) =>
            string.IsNullOrWhiteSpace(line.Location_Code) ? header.Location_Code : line.Location_Code;

        public async Task<ShipmentResult> ShipAsync(
            string orderNo,
            DateOnly postingDate,
            IReadOnlyDictionary<int, decimal> quantitiesToShip)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == orderNo);

            if (header == null)
            {
                return new ShipmentResult(false, $"Objednávka '{orderNo}' nebyla nalezena.", null);
            }

            if (SalesOrderStatus.IsLocked(header.Status))
            {
                return new ShipmentResult(false,
                    $"Objednávka {orderNo} je ve stavu '{header.Status}' a nelze z ní vydávat zboží.", null);
            }

            var requested = quantitiesToShip
                .Where(pair => pair.Value != 0m)
                .ToDictionary(pair => pair.Key, pair => pair.Value);

            if (requested.Count == 0)
            {
                return new ShipmentResult(false, "Není zadán žádný řádek k výdeji.", null);
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // UPDLOCK held for the rest of the transaction: two shipments posted against
                // the same order at once would otherwise both read the same Quantity_Shipped
                // and each ship the full outstanding quantity.
                var lines = await _context.SalesInvoiceLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Sales_Invoice_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {"Order"} AND Document_No = {orderNo}")
                    .ToListAsync();

                // ----------------------------------------------------------------
                // Pass 1: validate everything, write nothing. A shipment that cannot
                // be completed in full must not leave half of it on the ledger.
                // ----------------------------------------------------------------
                var planned = new List<(SalesInvoiceLine Line, decimal Quantity, string Location)>();

                foreach (var (lineNo, quantity) in requested.OrderBy(pair => pair.Key))
                {
                    var line = lines.FirstOrDefault(l => l.Line_No == lineNo);

                    if (line == null)
                    {
                        return new ShipmentResult(false, $"Řádek {lineNo} na objednávce {orderNo} neexistuje.", null);
                    }

                    if (!IsShippableType(line.Type))
                    {
                        return new ShipmentResult(false,
                            $"Řádek {lineNo} je typu {line.Type} - výdejem se zpracovávají jen řádky typu Item.", null);
                    }

                    var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == line.No_);

                    if (item == null)
                    {
                        return new ShipmentResult(false, $"Řádek {lineNo}: položka '{line.No_}' nebyla nalezena.", null);
                    }

                    if (item.Item_Type != "Inventory")
                    {
                        return new ShipmentResult(false,
                            $"Řádek {lineNo} (Item '{line.No_}'): položka není typu Inventory, výdejem se nezpracovává.", null);
                    }

                    var location = LocationOf(line, header);

                    if (string.IsNullOrWhiteSpace(location))
                    {
                        return new ShipmentResult(false,
                            $"Řádek {lineNo} (Item '{line.No_}'): Location Code musí být vyplněný.", null);
                    }

                    // Goods move at a location, so the user has to be allowed to work there.
                    if (!_currentUser.IsLocationAllowed(location))
                    {
                        return new ShipmentResult(false,
                            $"Řádek {lineNo} (Item '{line.No_}'): lokace {location} není mezi vašimi lokacemi, " +
                            "výdej nelze provést.", null);
                    }

                    if (quantity <= 0m)
                    {
                        return new ShipmentResult(false,
                            $"Řádek {lineNo}: množství k výdeji musí být kladné číslo.", null);
                    }

                    var outstanding = OutstandingQuantity(line);

                    if (quantity > outstanding)
                    {
                        return new ShipmentResult(false,
                            $"Řádek {lineNo} (Item '{line.No_}'): k výdeji zbývá {outstanding}, nelze vydat {quantity} - " +
                            "nelze vydat více, než je objednáno.", null);
                    }

                    planned.Add((line, quantity, location!));
                }

                var stockError = await CheckStockAsync(planned);

                if (stockError != null)
                {
                    return new ShipmentResult(false, stockError, null);
                }

                // ----------------------------------------------------------------
                // Pass 2: everything checks out - allocate the number and write.
                // ----------------------------------------------------------------
                var (shipmentNo, numberError) = await _numberSeriesService.GetNextNoAsync(
                    NoSeriesRegisters.SalesShipment, header.Branch_ID, header.Location_Code);

                if (string.IsNullOrEmpty(shipmentNo))
                {
                    await transaction.RollbackAsync();
                    return new ShipmentResult(false,
                        numberError ?? "Nepodařilo se přidělit číslo výdeje.", null);
                }

                _context.SalesShipmentHeaders.Add(new SalesShipmentHeader
                {
                    Shipment_No = shipmentNo,
                    Posting_Date = postingDate,
                    Sell_to_Customer_No = header.Customer_No,
                    Order_No = header.Document_No,
                    Branch_ID = header.Branch_ID,
                    Location_Code = header.Location_Code,
                    Posted_At = DateTime.Now,
                    Posted_By = _currentUser.UserName
                });

                // The header has to reach the database before its lines do - the shipment
                // lines carry a foreign key to it.
                await _context.SaveChangesAsync();

                var shipmentLineNo = 0;

                foreach (var (line, quantity, location) in planned)
                {
                    shipmentLineNo += 10000;

                    var (success, errorMessage, totalCost) = await InventoryFifoConsumer.ConsumeAsync(
                        _context, "Sale", line.No_!, location, quantity, shipmentNo, postingDate,
                        shipmentLineNo, header.Branch_ID);

                    if (!success)
                    {
                        // Pass 1 said there was enough; if the ledger disagrees now, something
                        // moved under us and the whole shipment goes back.
                        await transaction.RollbackAsync();
                        return new ShipmentResult(false, errorMessage, null);
                    }

                    _context.SalesShipmentLines.Add(new SalesShipmentLine
                    {
                        Shipment_No = shipmentNo,
                        Line_No = shipmentLineNo,
                        Order_No = header.Document_No,
                        Order_Line_No = line.Line_No,
                        Type = line.Type,
                        No_ = line.No_,
                        Description = line.Description,
                        Unit_of_Measure = line.Unit_of_Measure,
                        Quantity = quantity,
                        Location_Code = location,
                        Cost_Amount = totalCost,
                        Quantity_Invoiced = 0m
                    });

                    line.Quantity_Shipped = (line.Quantity_Shipped ?? 0m) + quantity;
                    line.Qty_Shipped_Not_Invoiced = (line.Qty_Shipped_Not_Invoiced ?? 0m) + quantity;
                    line.Qty_to_Ship = OutstandingQuantity(line);
                    line.Qty_to_Invoice = line.Qty_Shipped_Not_Invoiced;
                }

                header.Status = DeriveOrderStatus(lines);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new ShipmentResult(true, null, shipmentNo);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return new ShipmentResult(false, $"Výdej selhal, transakce byla vrácena zpět: {ex.Message}", null);
            }
        }

        /// <summary>
        /// Is there enough stock for everything on this shipment? Checked per item and
        /// location over the whole shipment at once, so two lines asking for the same part
        /// cannot both be told there is enough when together they exceed it.
        ///
        /// Reading the layers here also takes the UPDLOCK the consumption below relies on.
        /// </summary>
        private async Task<string?> CheckStockAsync(
            List<(SalesInvoiceLine Line, decimal Quantity, string Location)> planned)
        {
            foreach (var group in planned.GroupBy(p => (ItemNo: p.Line.No_!, p.Location)))
            {
                var itemNo = group.Key.ItemNo;
                var location = group.Key.Location;

                var layers = await _context.ItemLedgerEntries
                    .FromSqlInterpolated($@"
                        SELECT * FROM Item_Ledger_Entry WITH (UPDLOCK, ROWLOCK)
                        WHERE Item_No = {itemNo} AND Location_Code = {location} AND Is_Open = 1
                        ORDER BY Posting_Date, Entry_No")
                    .ToListAsync();

                var available = layers.Sum(l => l.Remaining_Quantity);
                var wanted = group.Sum(p => p.Quantity);

                if (available < wanted)
                {
                    return $"Nedostatek skladu pro položku '{itemNo}' na lokaci '{location}': " +
                           $"k dispozici {available}, požadováno {wanted}, chybí {wanted - available}.";
                }
            }

            return null;
        }

        /// <summary>
        /// How much of an item a location can still give out - what the shipment form offers
        /// as the default quantity, capped by what is physically there.
        /// </summary>
        public async Task<decimal> AvailableStockAsync(string? itemNo, string? locationCode)
        {
            if (string.IsNullOrWhiteSpace(itemNo) || string.IsNullOrWhiteSpace(locationCode))
            {
                return 0m;
            }

            return await _context.ItemLedgerEntries
                .Where(e => e.Item_No == itemNo && e.Location_Code == locationCode && e.Is_Open)
                .SumAsync(e => (decimal?)e.Remaining_Quantity) ?? 0m;
        }

        /// <summary>
        /// Open until something goes out, Shipped once every shippable line is fully out,
        /// Partially Shipped in between. Lines that are never shipped (Account, Service,
        /// Vehicle) do not hold the order open.
        /// </summary>
        public static string DeriveOrderStatus(IEnumerable<SalesInvoiceLine> lines)
        {
            var shippable = lines.Where(l => IsShippableType(l.Type)).ToList();

            if (shippable.Count == 0)
            {
                return SalesOrderStatus.Open;
            }

            if (shippable.All(l => OutstandingQuantity(l) <= 0m))
            {
                return SalesOrderStatus.Shipped;
            }

            if (shippable.Any(l => (l.Quantity_Shipped ?? 0m) > 0m))
            {
                return SalesOrderStatus.PartiallyShipped;
            }

            return SalesOrderStatus.Open;
        }
    }
}
