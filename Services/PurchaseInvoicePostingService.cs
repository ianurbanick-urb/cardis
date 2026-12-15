using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public class PurchaseInvoicePostingService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IReservationService _reservations;

        public PurchaseInvoicePostingService(
            CardisDbContext context,
            ICurrentUserService currentUser,
            IReservationService reservations)
        {
            _context = context;
            _currentUser = currentUser;
            _reservations = reservations;
        }

        public async Task<string?> ResolveVatGroupCodeAsync(string? type, string? no)
        {
            if (string.IsNullOrWhiteSpace(no))
            {
                return null;
            }

            switch (type)
            {
                case "Item":
                    var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == no);
                    return item?.VAT_Group;

                case "Model":
                    var model = await _context.VehicleModels.FirstOrDefaultAsync(m => m.Code == no);
                    return model?.VAT_Group;

                case "Account":
                    var account = await _context.ChartOfAccounts.FirstOrDefaultAsync(a => a.Account_No == no);
                    return account?.VAT_Group_Code;

                default:
                    return null;
            }
        }

        /// <summary>
        /// Posts the invoice, retrying the whole thing if the database picks this transaction
        /// as a deadlock victim. Two invoices billing the same receipt take the same locks in
        /// the same order, so a deadlock here is a collision, not a defect - and the user has
        /// no part to play in resolving it.
        /// </summary>
        public Task<PostingResult> PostAsync(string documentType, string no) =>
            ReservationPosting.RetryOnDeadlockAsync(_context, () => PostOnceAsync(documentType, no));

        private async Task<PostingResult> PostOnceAsync(string documentType, string no)
        {
            var header = await _context.PurchaseHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.No_ == no);

            if (header == null)
            {
                return new PostingResult(false, $"Doklad '{documentType} {no}' nebyl nalezen.");
            }

            if (header.Document_Type != "Invoice" && header.Document_Type != "Credit Memo")
            {
                return new PostingResult(false, "Lze zaúčtovat pouze doklady typu Invoice nebo Credit Memo.");
            }

            // Posting moves stock and money at a location; the user has to be allowed there.
            if (!_currentUser.IsLocationAllowed(header.Location_Code))
            {
                return new PostingResult(false,
                    $"Lokace {header.Location_Code} není mezi vašimi lokacemi, doklad nelze zaúčtovat.");
            }

            var isCreditMemo = header.Document_Type == "Credit Memo";

            var lines = await _context.PurchaseLines
                .Where(l => l.Document_Type == documentType && l.Document_No == no)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                return new PostingResult(false, "Doklad nemá žádné řádky.");
            }

            var vendorNo = !string.IsNullOrWhiteSpace(header.Pay_to_Vendor_No)
                ? header.Pay_to_Vendor_No
                : header.Buy_from_Vendor_No;

            if (string.IsNullOrWhiteSpace(vendorNo))
            {
                return new PostingResult(false, "Doklad nemá vyplněného Buy-from/Pay-to Vendor.");
            }

            // The document's own posting group first: it was copied from the vendor when
            // they were picked, so a vendor regrouped since then does not move where this
            // invoice posts. Documents written before that column existed have it empty and
            // still read the vendor's current group.
            var postingGroupCode = header.Vendor_Posting_Group;

            if (string.IsNullOrWhiteSpace(postingGroupCode))
            {
                postingGroupCode = await _context.Vendors
                    .Where(v => v.No_ == vendorNo)
                    .Select(v => v.VendorPostingGroup)
                    .FirstOrDefaultAsync();
            }

            if (string.IsNullOrWhiteSpace(postingGroupCode))
            {
                return new PostingResult(false, $"Dodavatel '{vendorNo}' nemá nastavenou Vendor Posting Group.");
            }

            var vendorPostingGroup = await _context.VendorPostingGroups
                .FirstOrDefaultAsync(g => g.Code == postingGroupCode);

            var payablesAccount = vendorPostingGroup?.Payables_Account;

            if (string.IsNullOrWhiteSpace(payablesAccount))
            {
                return new PostingResult(false,
                    $"Vendor Posting Group '{postingGroupCode}' nemá vyplněný Payables Account.");
            }

            // The vendor's own number for this document. Without it the payable cannot be
            // matched against what the supplier sent, and a second copy of the same invoice
            // has nothing to be recognised by.
            if (string.IsNullOrWhiteSpace(header.Vendor_Invoice_No))
            {
                return new PostingResult(false,
                    "Doklad nemá vyplněné číslo faktury dodavatele (Vendor Invoice No.).");
            }

            var postingDate = header.Posting_Date ?? DateOnly.FromDateTime(DateTime.Today);

            // Opened before line processing (not just before the final writes) because a Credit
            // Memo's FIFO inventory consumption below needs to run - and lock open layers -
            // inside the same transaction that the rest of the posting commits/rolls back with.
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var entries = new List<GLEntry>();
                var itemLedgerEntries = new List<ItemLedgerEntry>();

                // Line number -> price difference, carried from the line loop to the posted
                // lines written further down.
                var costAdjustments = new Dictionary<int, decimal>();

                // Lines that came from a goods receipt bill stock that is already in - this
                // posting must not move it a second time. Their receipt lines and the order
                // lines behind them are locked for the whole transaction, because the invoiced
                // quantities on both are read-modify-written below.
                var receiptLines = await LockReceiptLinesAsync(lines);
                var orderLines = await LockOrderLinesAsync(lines);

                foreach (var line in lines)
                {
                    // Goods with no goods named. Caught here so the refusal says that,
                    // instead of the missing product group or "part not found" this line
                    // would otherwise trip over further down.
                    var missingItem = DocumentLineTypes.MissingItemOn(line.Type, line.No_, line.Line_No);

                    if (missingItem != null)
                    {
                        return new PostingResult(false, missingItem);
                    }

                    string? debitAccount;
                    GeneralPostingSetup? genSetup = null;

                    if (line.Type == "Account")
                    {
                        debitAccount = line.No_;

                        if (string.IsNullOrWhiteSpace(debitAccount))
                        {
                            return new PostingResult(false, $"Řádek {line.Line_No}: chybí číslo účtu (No.).");
                        }
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(line.Product_Group_Code))
                        {
                            return new PostingResult(false,
                                $"Řádek {line.Line_No} ({line.Type} '{line.No_}'): chybí Product Group Code, nelze určit účet.");
                        }

                        genSetup = await _context.GeneralPostingSetups.FirstOrDefaultAsync(g =>
                            g.General_Group_Code == header.General_Group_Code && g.Product_Group_Code == line.Product_Group_Code);

                        if (genSetup == null)
                        {
                            return new PostingResult(false,
                                $"Chybí General Posting Setup pro kombinaci General Group '{header.General_Group_Code}' × Product Group '{line.Product_Group_Code}' (řádek {line.Line_No}).");
                        }

                        debitAccount = (line.Type == "Item" || line.Type == "Model")
                            ? genSetup.Inventory_Account
                            : genSetup.Purchase_Account;

                        if (string.IsNullOrWhiteSpace(debitAccount))
                        {
                            var accountLabel = (line.Type == "Item" || line.Type == "Model") ? "Inventory Account" : "Purchase Account";
                            return new PostingResult(false,
                                $"General Posting Setup ('{header.General_Group_Code}' × '{line.Product_Group_Code}') nemá vyplněný {accountLabel}.");
                        }
                    }

                    var vatGroupCode = await ResolveVatGroupCodeAsync(line.Type, line.No_);

                    if (string.IsNullOrWhiteSpace(vatGroupCode))
                    {
                        return new PostingResult(false,
                            $"Řádek {line.Line_No} ({line.Type} '{line.No_}'): nemá nastavenou VAT group.");
                    }

                    var vatSetup = await _context.VATPostingSetups.FirstOrDefaultAsync(v =>
                        v.Tax_Territory_Code == header.General_Group_Code && v.Product_VAT_Group_Code == vatGroupCode);

                    if (vatSetup == null)
                    {
                        return new PostingResult(false,
                            $"Chybí VAT Posting Setup pro kombinaci General Group '{header.General_Group_Code}' × VAT Group '{vatGroupCode}' (řádek {line.Line_No}).");
                    }

                    var lineAmount = line.Amount ?? 0m;
                    var lineQuantity = line.Quantity ?? 0m;

                    // What the inventory account gets, and what (if anything) is a price
                    // difference. Only a receipt-linked line can split these apart.
                    var inventoryAmount = lineAmount;
                    var costAdjustment = 0m;

                    if (line.Type == "Item")
                    {
                        var item = await _context.Items.FirstOrDefaultAsync(i => i.Code == line.No_);

                        if (item?.Item_Type == "Inventory")
                        {
                            if (string.IsNullOrWhiteSpace(line.Location_Code))
                            {
                                return new PostingResult(false,
                                    $"Řádek {line.Line_No} (Item '{line.No_}'): položka je typu Inventory, Location Code musí být vyplněný.");
                            }

                            var quantity = line.Quantity ?? 0m;

                            if (quantity <= 0m)
                            {
                                return new PostingResult(false,
                                    $"Řádek {line.Line_No} (Item '{line.No_}'): Quantity musí být kladné číslo.");
                            }

                            if (isCreditMemo)
                            {
                                // Returning previously received stock to the vendor - take it
                                // back out FIFO. The GL impact still uses the entered lineAmount
                                // (the credited price), not the FIFO cost - the two are
                                // independent concerns here, same as a normal Purchase Invoice
                                // never re-derives its GL amount from stock valuation either.
                                // No reservedFor: returning goods to the vendor has no claim
                                // on what a sales order was promised, so only free stock goes
                                // back.
                                var (success, errorMessage, _) = await InventoryFifoConsumer.ConsumeAsync(
                                    _context, "Purchase Return", line.No_!, line.Location_Code!, quantity, no, postingDate,
                                    userName: _currentUser.UserName);

                                if (!success)
                                {
                                    return new PostingResult(false, errorMessage);
                                }
                            }
                            else if (!string.IsNullOrWhiteSpace(line.Receipt_No))
                            {
                                // Invoiced from a receipt: the goods are on stock since the
                                // receipt was posted, so nothing is added here - only the
                                // invoiced quantities move, and the receipt's valuation is
                                // corrected if the vendor billed a different price.
                                var receipt = await ApplyReceiptInvoicingAsync(
                                    line, quantity, lineAmount, receiptLines, orderLines,
                                    genSetup?.Adjusted_Cost_Account, header.General_Group_Code ?? "");

                                if (receipt.Error != null)
                                {
                                    return new PostingResult(false, receipt.Error);
                                }

                                inventoryAmount = receipt.InventoryAmount;
                                costAdjustment = receipt.CostAdjustment;

                                if (costAdjustment != 0m)
                                {
                                    costAdjustments[line.Line_No] = costAdjustment;
                                }
                            }
                            else
                            {
                                itemLedgerEntries.Add(new ItemLedgerEntry
                                {
                                    Entry_Type = "Purchase",
                                    Item_No = line.No_!,
                                    Location_Code = line.Location_Code!,
                                    Document_No = no,
                                    Posting_Date = postingDate,
                                    Quantity = quantity,
                                    Cost_Amount = lineAmount,
                                    Unit_Cost = Math.Round(lineAmount / quantity, 2),
                                    Remaining_Quantity = quantity,
                                    Is_Open = true,
                                    Branch_ID = header.Branch_ID
                                });
                            }
                        }
                    }

                    // Lines that are never received (Account, and anything else outside the
                    // receipt flow) are invoiced straight off the order, so only the order
                    // line's invoiced quantity moves.
                    if (!isCreditMemo && line.Type != "Item" && !string.IsNullOrWhiteSpace(line.Purch_Order_No))
                    {
                        var orderLine = FindOrderLine(orderLines, line.Purch_Order_No, line.Order_Line_No);

                        if (orderLine != null)
                        {
                            orderLine.Quantity_Invoiced = (orderLine.Quantity_Invoiced ?? 0m) + lineQuantity;
                            orderLine.Qty_to_Invoice = 0m;
                        }
                    }

                    if (inventoryAmount != 0m)
                    {
                        entries.Add(new GLEntry
                        {
                            Account_No = debitAccount!,
                            Debit_Amount = inventoryAmount,
                            Description = $"{line.Type} {line.No_} - {line.Description}"
                        });
                    }

                    if (costAdjustment != 0m)
                    {
                        // Debit when the vendor charged more than the goods were received at,
                        // credit when less. Either way the books balance and the stock keeps
                        // the value it was actually taken in at.
                        var adjustmentAccount = genSetup!.Adjusted_Cost_Account!;
                        var description = $"Cenový rozdíl - příjem {line.Receipt_No}";

                        entries.Add(costAdjustment > 0m
                            ? new GLEntry
                            {
                                Account_No = adjustmentAccount,
                                Debit_Amount = costAdjustment,
                                Description = description
                            }
                            : new GLEntry
                            {
                                Account_No = adjustmentAccount,
                                Credit_Amount = -costAdjustment,
                                Description = description
                            });
                    }

                    var vatAmount = Math.Round(lineAmount * (line.VAT_Percent ?? 0m) / 100m, 2);

                    if (vatAmount != 0m)
                    {
                        if (string.IsNullOrWhiteSpace(vatSetup.Purchase_VAT_Account))
                        {
                            return new PostingResult(false,
                                $"VAT Posting Setup ('{header.General_Group_Code}' × '{vatGroupCode}') nemá vyplněný Purchase VAT Account.");
                        }

                        entries.Add(new GLEntry
                        {
                            Account_No = vatSetup.Purchase_VAT_Account,
                            Debit_Amount = vatAmount,
                            Description = $"DPH {line.VAT_Percent}% - řádek {line.Line_No}"
                        });
                    }
                }

                entries.Add(new GLEntry
                {
                    Account_No = payablesAccount,
                    Credit_Amount = header.Amount_Including_VAT ?? 0m,
                    Description = $"Závazek - {vendorNo} - {documentType} {no}"
                });

                var sumDebit = entries.Sum(e => e.Debit_Amount);
                var sumCredit = entries.Sum(e => e.Credit_Amount);
                var diff = Math.Round(sumDebit - sumCredit, 2);

                if (diff != 0m)
                {
                    var roundingSetup = await _context.GeneralPostingSetups.FirstOrDefaultAsync(g =>
                        g.General_Group_Code == header.General_Group_Code && g.Rounding_Account != null);

                    if (roundingSetup?.Rounding_Account == null)
                    {
                        return new PostingResult(false,
                            $"Rozdíl zaokrouhlení {diff} Kč, ale pro General Group '{header.General_Group_Code}' není v General Posting Setup nastaven Rounding Account.");
                    }

                    entries.Add(diff > 0
                        ? new GLEntry { Account_No = roundingSetup.Rounding_Account, Credit_Amount = diff, Description = "Zaokrouhlení" }
                        : new GLEntry { Account_No = roundingSetup.Rounding_Account, Debit_Amount = -diff, Description = "Zaokrouhlení" });
                }

                if (isCreditMemo)
                {
                    // A Credit Memo reverses everything a same-shaped Invoice would post -
                    // built the exact same debit/credit entries above, then flip them here
                    // instead of re-deriving the whole accounts/amounts logic a second time.
                    foreach (var entry in entries)
                    {
                        (entry.Debit_Amount, entry.Credit_Amount) = (entry.Credit_Amount, entry.Debit_Amount);
                    }
                }

                _context.PostedPurchaseInvoiceHeaders.Add(new PostedPurchaseInvoiceHeader
                {
                    Document_No = header.No_,
                    Document_Type = header.Document_Type,
                    Buy_from_Vendor_No = header.Buy_from_Vendor_No,
                    Pay_to_Vendor_No = header.Pay_to_Vendor_No,
                    Vendor_Posting_Group = postingGroupCode,
                    Purch_Order_Type = header.Purch_Order_Type,
                    Posting_Date = header.Posting_Date,
                    Document_Date = header.Document_Date,
                    Due_Date = header.Due_Date,
                    Vendor_Invoice_No = header.Vendor_Invoice_No,
                    Currency_Code = header.Currency_Code,
                    General_Group_Code = header.General_Group_Code,
                    VAT_Group_Code = header.VAT_Group_Code,
                    Amount = header.Amount,
                    Amount_Including_VAT = header.Amount_Including_VAT,
                    Branch_ID = header.Branch_ID,
                    Location_Code = header.Location_Code,
                    Posted_At = DateTime.Now,
                    Posted_By = null
                });

                foreach (var line in lines)
                {
                    _context.PostedPurchaseInvoiceLines.Add(new PostedPurchaseInvoiceLine
                    {
                        Document_No = line.Document_No,
                        Line_No = line.Line_No,
                        Type = line.Type,
                        No_ = line.No_,
                        Description = line.Description,
                        Quantity = line.Quantity,
                        Direct_Unit_Cost = line.Direct_Unit_Cost,
                        Product_Group_Code = line.Product_Group_Code,
                        VAT_Prod_Posting_Group = await ResolveVatGroupCodeAsync(line.Type, line.No_),
                        Amount = line.Amount,
                        Amount_Including_VAT = line.Amount_Including_VAT,
                        VAT_Percent = line.VAT_Percent,
                        Receipt_No = line.Receipt_No,
                        Receipt_Line_No = line.Receipt_Line_No,
                        Cost_Adjustment_Amount = costAdjustments.TryGetValue(line.Line_No, out var adjustment)
                            ? adjustment
                            : 0m
                    });

                    if (!isCreditMemo && line.Type == "Model" && !string.IsNullOrWhiteSpace(line.VIN))
                    {
                        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == line.VIN);

                        if (vehicle == null)
                        {
                            vehicle = new Vehicle { VIN = line.VIN };
                            _context.Vehicles.Add(vehicle);
                        }

                        vehicle.Model_No = line.No_;
                        vehicle.Vendor_No = vendorNo;
                        vehicle.Purchase_Price = line.Amount;
                        vehicle.Blocked = false;
                        vehicle.Location_Code = line.Location_Code;
                        vehicle.Last_Date_Modified = postingDate;
                    }
                }

                foreach (var entry in entries)
                {
                    entry.Document_No = no;
                    entry.Document_Type = isCreditMemo ? "Purchase Credit Memo" : "Purchase Invoice";
                    entry.Posting_Date = postingDate;
                    entry.Branch_ID = header.Branch_ID;
                    entry.Location_Code = header.Location_Code;
                    _context.GLEntries.Add(entry);
                }

                _context.ItemLedgerEntries.AddRange(itemLedgerEntries);

                await CloseFinishedOrdersAsync(orderLines);

                _context.PurchaseLines.RemoveRange(lines);
                _context.PurchaseHeaders.Remove(header);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                // Committed; from here a disagreement between the entries and the cached sums
                // is a fault in the posting path, so the check runs and says so in the log.
                await _reservations.AuditAfterPostingAsync(no, lines.Select(l => l.No_));

                return new PostingResult(true, null);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return new PostingResult(false, $"Zaúčtování selhalo, transakce byla vrácena zpět: {ex.Message}");
            }
        }

        private static PurchaseLine? FindOrderLine(List<PurchaseLine> orderLines, string? orderNo, int? orderLineNo) =>
            string.IsNullOrWhiteSpace(orderNo) || orderLineNo == null
                ? null
                : orderLines.FirstOrDefault(o => o.Document_No == orderNo && o.Line_No == orderLineNo);

        private async Task<List<PurchaseReceiptLine>> LockReceiptLinesAsync(List<PurchaseLine> invoiceLines)
        {
            var locked = new List<PurchaseReceiptLine>();

            var receiptNos = invoiceLines
                .Where(l => !string.IsNullOrWhiteSpace(l.Receipt_No))
                .Select(l => l.Receipt_No!)
                .Distinct()
                .ToList();

            foreach (var receiptNo in receiptNos)
            {
                locked.AddRange(await _context.PurchaseReceiptLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Purchase_Receipt_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Receipt_No = {receiptNo}")
                    .ToListAsync());
            }

            return locked;
        }

        private async Task<List<PurchaseLine>> LockOrderLinesAsync(List<PurchaseLine> invoiceLines)
        {
            var locked = new List<PurchaseLine>();

            var orderNos = invoiceLines
                .Where(l => !string.IsNullOrWhiteSpace(l.Purch_Order_No))
                .Select(l => l.Purch_Order_No!)
                .Distinct()
                .ToList();

            foreach (var orderNo in orderNos)
            {
                locked.AddRange(await _context.PurchaseLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Purchase_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {"Order"} AND Document_No = {orderNo}")
                    .ToListAsync());
            }

            return locked;
        }

        /// <summary>
        /// Bills a quantity that is already on stock: checks it against what the receipt line
        /// still has open, corrects the receipt's inbound layer when the vendor's price differs
        /// from the one the goods were received at, and moves the invoiced quantities on both
        /// the receipt line and the order line behind it.
        /// </summary>
        /// <summary>
        /// What invoicing one receipt line did to the books: how much of the line's amount is
        /// the cost of the goods, and how much is a price difference that the stock layer
        /// could not absorb.
        /// </summary>
        private sealed record ReceiptInvoicingResult(
            string? Error,
            decimal InventoryAmount,
            decimal CostAdjustment);

        private async Task<ReceiptInvoicingResult> ApplyReceiptInvoicingAsync(
            PurchaseLine line, decimal quantity, decimal lineAmount,
            List<PurchaseReceiptLine> receiptLines, List<PurchaseLine> orderLines,
            string? adjustedCostAccount, string generalGroupCode)
        {
            static ReceiptInvoicingResult Refuse(string message) =>
                new ReceiptInvoicingResult(message, 0m, 0m);

            var receiptLine = receiptLines.FirstOrDefault(r =>
                r.Receipt_No == line.Receipt_No && r.Line_No == line.Receipt_Line_No);

            if (receiptLine == null)
            {
                return Refuse($"Řádek {line.Line_No}: příjem '{line.Receipt_No}' řádek {line.Receipt_Line_No} nebyl nalezen.");
            }

            var openQuantity = (receiptLine.Quantity ?? 0m) - receiptLine.Quantity_Invoiced;

            if (quantity > openQuantity)
            {
                return Refuse($"Řádek {line.Line_No} (příjem {receiptLine.Receipt_No}/{receiptLine.Line_No}): " +
                              $"nevyfakturováno zůstává {openQuantity}, nelze fakturovat {quantity}.");
            }

            var invoicedUnitCost = line.Direct_Unit_Cost ?? 0m;
            var receiptUnitCost = receiptLine.Direct_Unit_Cost ?? 0m;

            // No disagreement about the price: the whole amount is the cost of the goods.
            var result = new ReceiptInvoicingResult(null, lineAmount, 0m);

            if (invoicedUnitCost != receiptUnitCost)
            {
                var layer = await _context.ItemLedgerEntries.FirstOrDefaultAsync(e =>
                    e.Receipt_No == receiptLine.Receipt_No && e.Document_Line_No == receiptLine.Line_No);

                if (layer == null)
                {
                    return Refuse($"Řádek {line.Line_No}: k příjmu {receiptLine.Receipt_No}/{receiptLine.Line_No} " +
                                  "nebyla nalezena skladová vrstva, cenový rozdíl nelze opravit.");
                }

                // Untouched means nothing has left: the quantity is whole and no application
                // points at it. A reservation only promises the goods to someone, it does not
                // move them, so a reserved layer is still untouched.
                var untouched = layer.Remaining_Quantity == layer.Quantity
                    && !await _context.ItemApplicationEntries.AnyAsync(a => a.Inbound_Entry_No == layer.Entry_No);

                if (untouched && quantity == layer.Quantity)
                {
                    // The whole layer, and nothing has been sold out of it: the new price is
                    // simply the right one, so the stock is worth what the vendor charged.
                    layer.Unit_Cost = invoicedUnitCost;
                    layer.Cost_Amount = Math.Round(layer.Quantity * invoicedUnitCost, 2);
                }
                else
                {
                    // Either goods have gone out at the old cost - which is already in
                    // somebody's COGS and cannot be rewritten - or this invoice covers only
                    // part of the layer, so revaluing all of it would charge the difference to
                    // quantities nobody has billed yet. The layer stays as it is; inventory is
                    // debited with what the stock actually holds, and the difference gets its
                    // own account.
                    if (string.IsNullOrWhiteSpace(adjustedCostAccount))
                    {
                        return Refuse($"Chybí účet adjustovaných nákladů v matici pro " +
                                      $"{generalGroupCode} × {line.Product_Group_Code}.");
                    }

                    var inventoryAmount = Math.Round(quantity * receiptUnitCost, 2);

                    result = new ReceiptInvoicingResult(
                        null,
                        inventoryAmount,
                        Math.Round(lineAmount - inventoryAmount, 2));
                }
            }

            receiptLine.Quantity_Invoiced += quantity;

            var orderLine = FindOrderLine(orderLines, line.Purch_Order_No, line.Order_Line_No)
                ?? FindOrderLine(orderLines, receiptLine.Order_No, receiptLine.Order_Line_No);

            if (orderLine != null)
            {
                orderLine.Quantity_Invoiced = (orderLine.Quantity_Invoiced ?? 0m) + quantity;
                orderLine.Qty_Rcd_Not_Invoiced = Math.Max((orderLine.Qty_Rcd_Not_Invoiced ?? 0m) - quantity, 0m);
                orderLine.Amt_Rcd_Not_Invoiced = orderLine.Qty_Rcd_Not_Invoiced == 0m
                    ? 0m
                    : Math.Max((orderLine.Amt_Rcd_Not_Invoiced ?? 0m) - quantity * receiptUnitCost, 0m);
                orderLine.Qty_to_Invoice = orderLine.Qty_Rcd_Not_Invoiced;
            }

            return result;
        }

        /// <summary>
        /// An order with nothing left to receive or invoice has nothing left to track, so it
        /// goes in the same transaction as the invoice that finished it - the same way the
        /// invoice draft itself does. Orders still carrying something open only get their
        /// status refreshed.
        /// </summary>
        private async Task CloseFinishedOrdersAsync(List<PurchaseLine> orderLines)
        {
            foreach (var orderNo in orderLines.Select(o => o.Document_No).Distinct().ToList())
            {
                var linesOfOrder = orderLines.Where(o => o.Document_No == orderNo).ToList();

                var orderHeader = await _context.PurchaseHeaders
                    .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.No_ == orderNo);

                if (orderHeader == null)
                {
                    continue;
                }

                if (linesOfOrder.All(IsOrderLineFinished))
                {
                    _context.PurchaseLines.RemoveRange(linesOfOrder);
                    _context.PurchaseHeaders.Remove(orderHeader);
                }
                else
                {
                    orderHeader.Status = PurchaseReceiptPostingService.DeriveOrderStatus(linesOfOrder);
                }
            }
        }

        private static bool IsOrderLineFinished(PurchaseLine line)
        {
            var quantity = line.Quantity ?? 0m;
            var invoiced = line.Quantity_Invoiced ?? 0m;

            if (!PurchaseReceiptPostingService.IsReceivableType(line.Type))
            {
                return invoiced >= quantity;
            }

            return (line.Quantity_Received ?? 0m) >= quantity && invoiced >= quantity;
        }
    }
}
