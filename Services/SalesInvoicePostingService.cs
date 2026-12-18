using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public record PostingResult(bool Success, string? ErrorMessage);

    public class SalesInvoicePostingService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IReservationService _reservations;

        public SalesInvoicePostingService(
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

                case "Vehicle":
                    var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == no);
                    if (vehicle?.Model_No == null)
                    {
                        return null;
                    }

                    var model = await _context.VehicleModels.FirstOrDefaultAsync(m => m.Code == vehicle.Model_No);
                    return model?.VAT_Group;

                case "Account":
                    var account = await _context.ChartOfAccounts.FirstOrDefaultAsync(a => a.Account_No == no);
                    return account?.VAT_Group_Code;

                case "Labor":
                    var labor = await _context.Labors.FirstOrDefaultAsync(l => l.Code == no);
                    return labor?.VAT_Group_Code;

                default:
                    return null;
            }
        }

        public async Task<PostingResult> PostAsync(string documentType, string documentNo)
        {
            var header = await _context.SalesInvoiceHeaders
                .FirstOrDefaultAsync(h => h.Document_Type == documentType && h.Document_No == documentNo);

            if (header == null)
            {
                return new PostingResult(false, $"Doklad '{documentType} {documentNo}' nebyl nalezen.");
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

            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == documentNo)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                return new PostingResult(false, "Doklad nemá žádné řádky.");
            }

            string? receivablesAccount = null;

            // The document's own posting group first: it was copied from the customer when
            // they were picked, and a customer moved to another group since then must not
            // change where this invoice posts. Documents written before that column existed
            // have it empty, so they still read the customer's current group.
            var postingGroupCode = header.Customer_Posting_Group;

            // The invoice is made out to the payer, so the receivable is theirs: that is
            // what the payer field means. Ordinarily they are the same customer, and a
            // document written before the field existed has none - then it is the buyer.
            var payerNo = string.IsNullOrWhiteSpace(header.Bill_to_Customer_No)
                ? header.Customer_No
                : header.Bill_to_Customer_No;

            if (string.IsNullOrWhiteSpace(postingGroupCode) && !string.IsNullOrWhiteSpace(payerNo))
            {
                postingGroupCode = await _context.Customers
                    .Where(c => c.CustomerNo == payerNo)
                    .Select(c => c.CustomerPostingGroup)
                    .FirstOrDefaultAsync();
            }

            if (!string.IsNullOrWhiteSpace(postingGroupCode))
            {
                var custPostingGroup = await _context.CustomerPostingGroups
                    .FirstOrDefaultAsync(g => g.Code == postingGroupCode);

                receivablesAccount = custPostingGroup?.Receivables_Account;
            }

            if (string.IsNullOrWhiteSpace(receivablesAccount))
            {
                return new PostingResult(false,
                    $"Zákazník '{payerNo}' nemá (přes Customer Posting Group) nastavený Receivables Account.");
            }

            var postingDate = header.Posting_Date ?? DateOnly.FromDateTime(DateTime.Today);

            // Opened before line processing (not just before the final writes) because FIFO
            // inventory consumption below needs to run - and lock open layers - inside the
            // same transaction that the rest of the posting commits/rolls back with.
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                // Locked for the rest of the transaction: the invoiced quantities on the
                // shipment and on the order behind it move below, and two invoices billing
                // the same shipment at once would otherwise both see it as fully open.
                var shipmentLines = await LockShipmentLinesAsync(lines);
                var orderLines = await LockOrderLinesAsync(lines, shipmentLines);

                var entries = new List<GLEntry>();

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

                    if (line.Type == "Comment")
                    {
                        continue;
                    }

                    string? salesAccount;
                    GeneralPostingSetup? genSetup = null;

                    if (line.Type == "Account")
                    {
                        salesAccount = line.No_;

                        if (string.IsNullOrWhiteSpace(salesAccount))
                        {
                            return new PostingResult(false, $"Řádek {line.Line_No}: chybí číslo účtu (No.).");
                        }
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(line.Product_Group_Code))
                        {
                            return new PostingResult(false,
                                $"Řádek {line.Line_No} ({line.Type} '{line.No_}'): chybí Product Group Code, nelze určit účet tržeb.");
                        }

                        genSetup = await _context.GeneralPostingSetups.FirstOrDefaultAsync(g =>
                            g.General_Group_Code == header.General_Group_Code && g.Product_Group_Code == line.Product_Group_Code);

                        if (genSetup == null)
                        {
                            return new PostingResult(false,
                                $"Chybí General Posting Setup pro kombinaci General Group '{header.General_Group_Code}' × Product Group '{line.Product_Group_Code}' (řádek {line.Line_No}).");
                        }

                        salesAccount = genSetup.Sales_Account;

                        if (string.IsNullOrWhiteSpace(salesAccount))
                        {
                            return new PostingResult(false,
                                $"General Posting Setup ('{header.General_Group_Code}' × '{line.Product_Group_Code}') nemá vyplněný Sales Account.");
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

                    var lineAmount = line.Line_Amount ?? 0m;

                    if (lineAmount != 0m)
                    {
                        entries.Add(new GLEntry
                        {
                            Account_No = salesAccount!,
                            Credit_Amount = lineAmount,
                            Description = $"{line.Type} {line.No_} - {line.Description}"
                        });
                    }

                    var vatAmount = Math.Round(lineAmount * (line.VAT_Percent ?? 0m) / 100m, 2);

                    if (vatAmount != 0m)
                    {
                        if (string.IsNullOrWhiteSpace(vatSetup.Sales_VAT_Account))
                        {
                            return new PostingResult(false,
                                $"VAT Posting Setup ('{header.General_Group_Code}' × '{vatGroupCode}') nemá vyplněný Sales VAT Account.");
                        }

                        entries.Add(new GLEntry
                        {
                            Account_No = vatSetup.Sales_VAT_Account,
                            Credit_Amount = vatAmount,
                            Description = $"DPH {line.VAT_Percent}% - řádek {line.Line_No}"
                        });
                    }

                    if (line.Type == "Item" || line.Type == "Vehicle")
                    {
                        decimal costAmount;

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
                                    // Customer returned the goods - put it back into stock as a
                                    // fresh open layer. There is no link back to the original
                                    // sale here, so the only cost basis available is the Item's
                                    // static Unit_Cost (same fallback the non-Inventory branch
                                    // below already uses).
                                    costAmount = (item.Unit_Cost ?? 0m) * quantity;

                                    _context.ItemLedgerEntries.Add(new ItemLedgerEntry
                                    {
                                        Entry_Type = "Sales Return",
                                        Item_No = line.No_!,
                                        Location_Code = line.Location_Code!,
                                        Document_No = documentNo,
                                        Posting_Date = postingDate,
                                        Quantity = quantity,
                                        Cost_Amount = costAmount,
                                        Unit_Cost = item.Unit_Cost ?? 0m,
                                        Remaining_Quantity = quantity,
                                        Is_Open = true,
                                        Branch_ID = header.Branch_ID
                                    });
                                }
                                else if (!string.IsNullOrWhiteSpace(line.Shipment_No))
                                {
                                    // Billed from a shipment: the goods left stock when that
                                    // shipment was posted, so nothing moves on the ledger here.
                                    // Only the invoiced quantities advance, and the cost is the
                                    // share of what the shipment actually consumed.
                                    var (shipmentError, shippedCost) = ApplyShipmentInvoicing(
                                        line, quantity, shipmentLines, orderLines);

                                    if (shipmentError != null)
                                    {
                                        return new PostingResult(false, shipmentError);
                                    }

                                    costAmount = shippedCost;
                                }
                                else
                                {
                                    // A direct invoice - no order, no shipment - still has to
                                    // take the goods off stock, so it consumes FIFO itself.
                                    //
                                    // An invoice made from an order wholesale (the pre-shipment
                                    // shortcut) is the same code path, but it is not a stranger
                                    // to the goods: whatever the order line reserved is its to
                                    // use, which is what reservedFor says here. A direct
                                    // invoice passes null and may only touch free stock.
                                    var reservedFor = !string.IsNullOrWhiteSpace(line.Order_No) && line.Order_Line_No.HasValue
                                        ? ReservationDemand.SalesLine(line.Order_No!, line.Order_Line_No.Value)
                                        : null;

                                    var (success, errorMessage, totalCost) = await InventoryFifoConsumer.ConsumeAsync(
                                        _context, "Sale", line.No_!, line.Location_Code!, quantity, documentNo, postingDate,
                                        line.Line_No, header.Branch_ID,
                                        reservedFor: reservedFor,
                                        userName: _currentUser.UserName);

                                    if (!success)
                                    {
                                        return new PostingResult(false, errorMessage);
                                    }

                                    costAmount = totalCost;
                                }
                            }
                            else
                            {
                                costAmount = item?.Unit_Cost ?? 0m;
                            }
                        }
                        else
                        {
                            costAmount = (await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == line.No_))?.Purchase_Price ?? 0m;
                        }

                        if (costAmount != 0m)
                        {
                            if (string.IsNullOrWhiteSpace(genSetup!.COGS_Account) || string.IsNullOrWhiteSpace(genSetup.Inventory_Account))
                            {
                                return new PostingResult(false,
                                    $"General Posting Setup ('{header.General_Group_Code}' × '{line.Product_Group_Code}') nemá vyplněný COGS Account nebo Inventory Account.");
                            }

                            entries.Add(new GLEntry
                            {
                                Account_No = genSetup.COGS_Account,
                                Debit_Amount = costAmount,
                                Description = $"Náklad - {line.Type} {line.No_}"
                            });

                            entries.Add(new GLEntry
                            {
                                Account_No = genSetup.Inventory_Account,
                                Credit_Amount = costAmount,
                                Description = $"Sklad - {line.Type} {line.No_}"
                            });
                        }
                    }

                    // Lines that never go through a shipment (Account, Service, Labor) are
                    // invoiced straight off the order, so only the order line's invoiced
                    // quantity moves.
                    if (!isCreditMemo
                        && string.IsNullOrWhiteSpace(line.Shipment_No)
                        && !string.IsNullOrWhiteSpace(line.Order_No))
                    {
                        ApplyOrderInvoicing(line.Order_No, line.Order_Line_No, line.Quantity ?? 0m, orderLines);
                    }
                }

                entries.Add(new GLEntry
                {
                    Account_No = receivablesAccount,
                    Debit_Amount = header.Amount_Including_VAT ?? 0m,
                    Description = $"Pohledávka - {payerNo} - {documentNo}"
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
                    // A Credit Memo reverses everything a same-shaped Invoice would post - built
                    // the exact same debit/credit entries above, then flip them here instead of
                    // re-deriving the whole accounts/amounts logic a second time.
                    foreach (var entry in entries)
                    {
                        (entry.Debit_Amount, entry.Credit_Amount) = (entry.Credit_Amount, entry.Debit_Amount);
                    }
                }

                _context.PostedSalesInvoiceHeaders.Add(new PostedSalesInvoiceHeader
                {
                    Document_No = header.Document_No,
                    Document_Type = header.Document_Type,
                    Posting_Date = header.Posting_Date,
                    Document_Date = header.Document_Date,
                    Due_Date = header.Due_Date,
                    Customer_No = header.Customer_No,
                    Customer_Posting_Group = postingGroupCode,
                    Purch_Order_Type = header.Purch_Order_Type,
                    Item_Sales_Price_Group = header.Item_Sales_Price_Group,
                    Salesperson_Code = header.Salesperson_Code,
                    Bill_to_Customer_No = header.Bill_to_Customer_No ?? header.Customer_No,
                    Bill_to_Customer_Name = header.Bill_to_Customer_Name ?? header.Sell_to_Customer_Name,
                    Phone_No = header.Phone_No,
                    E_Mail = header.E_Mail,
                    General_Group_Code = header.General_Group_Code,
                    VAT_Group_Code = header.VAT_Group_Code,
                    Currency_Code = header.Currency_Code,
                    Amount = header.Amount,
                    Amount_Including_VAT = header.Amount_Including_VAT,
                    Branch_ID = header.Branch_ID,
                    Location_Code = header.Location_Code,
                    Posted_At = DateTime.Now,
                    Posted_By = null
                });

                foreach (var line in lines)
                {
                    _context.PostedSalesInvoiceLines.Add(new PostedSalesInvoiceLine
                    {
                        Document_No = line.Document_No,
                        Line_No = line.Line_No,
                        Type = line.Type,
                        No_ = line.No_,
                        Description = line.Description,
                        Quantity = line.Quantity,
                        Unit_Price = line.Unit_Price,
                        Line_Discount_Percent = line.Line_Discount_Percent,
                        Product_Group_Code = line.Product_Group_Code,
                        VAT_Prod_Posting_Group = line.VAT_Prod_Posting_Group,
                        Line_Amount = line.Line_Amount,
                        VAT_Percent = line.VAT_Percent,
                        Amount_Including_VAT = line.Amount_Including_VAT
                            ?? (line.Line_Amount.HasValue
                                ? line.Line_Amount * (1 + (line.VAT_Percent ?? 0m) / 100m)
                                : null),
                        Shipment_No = line.Shipment_No,
                        Shipment_Line_No = line.Shipment_Line_No,
                        Order_No = line.Order_No,
                        Order_Line_No = line.Order_Line_No
                    });

                    if (!isCreditMemo && line.Type == "Vehicle" && !string.IsNullOrWhiteSpace(line.No_))
                    {
                        var vehicle = await _context.Vehicles.FirstOrDefaultAsync(v => v.VIN == line.No_);

                        if (vehicle != null)
                        {
                            vehicle.Blocked = true;
                            vehicle.Customer_No = header.Customer_No;
                            vehicle.Vehicle_Status = "Sold";
                            vehicle.Last_Date_Modified = postingDate;
                        }
                    }
                }

                foreach (var entry in entries)
                {
                    entry.Document_No = documentNo;
                    entry.Document_Type = isCreditMemo ? "Sales Credit Memo" : "Sales Invoice";
                    entry.Posting_Date = postingDate;
                    entry.Branch_ID = header.Branch_ID;
                    entry.Location_Code = header.Location_Code;
                    _context.GLEntries.Add(entry);
                }

                if (!isCreditMemo)
                {
                    await CloseFinishedOrdersAsync(orderLines);
                }

                _context.SalesInvoiceLines.RemoveRange(lines);
                _context.SalesInvoiceHeaders.Remove(header);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                // Committed; from here a disagreement between the entries and the cached sums
                // is a fault in the posting path, so the check runs and says so in the log.
                await _reservations.AuditAfterPostingAsync(documentNo, lines.Select(l => l.No_));

                return new PostingResult(true, null);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return new PostingResult(false, $"Zaúčtování selhalo, transakce byla vrácena zpět: {ex.Message}");
            }
        }

        /// <summary>
        /// Bills a quantity against the shipment line it came from: the shipment's invoiced
        /// quantity and the order line behind it move, and the cost of the goods is the share
        /// of what that shipment took out of stock. No ledger entry is written - the goods
        /// left when the shipment was posted.
        /// </summary>
        private static (string? Error, decimal Cost) ApplyShipmentInvoicing(
            SalesInvoiceLine line,
            decimal quantity,
            List<SalesShipmentLine> shipmentLines,
            List<SalesInvoiceLine> orderLines)
        {
            var shipmentLine = shipmentLines.FirstOrDefault(s =>
                s.Shipment_No == line.Shipment_No && s.Line_No == line.Shipment_Line_No);

            if (shipmentLine == null)
            {
                return ($"Řádek {line.Line_No}: výdej '{line.Shipment_No}' řádek {line.Shipment_Line_No} " +
                        "nebyl nalezen.", 0m);
            }

            var shipped = shipmentLine.Quantity ?? 0m;
            var openQuantity = shipped - shipmentLine.Quantity_Invoiced;

            if (quantity > openQuantity)
            {
                return ($"Řádek {line.Line_No} (výdej {shipmentLine.Shipment_No}/{shipmentLine.Line_No}): " +
                        $"k fakturaci zbývá {openQuantity}, nelze fakturovat {quantity}.", 0m);
            }

            // Pro rata, so billing a shipment in parts splits exactly the cost that shipment
            // consumed - and the parts add up to it, never to a re-valued amount.
            var cost = shipped == 0m
                ? 0m
                : Math.Round(shipmentLine.Cost_Amount * quantity / shipped, 2);

            shipmentLine.Quantity_Invoiced += quantity;

            ApplyOrderInvoicing(shipmentLine.Order_No, shipmentLine.Order_Line_No, quantity, orderLines);

            return (null, cost);
        }

        /// <summary>Moves an order line's invoiced quantities; silent when there is no order.</summary>
        private static void ApplyOrderInvoicing(
            string? orderNo, int? orderLineNo, decimal quantity, List<SalesInvoiceLine> orderLines)
        {
            if (string.IsNullOrWhiteSpace(orderNo) || orderLineNo == null)
            {
                return;
            }

            var orderLine = orderLines.FirstOrDefault(o =>
                o.Document_No == orderNo && o.Line_No == orderLineNo);

            if (orderLine == null)
            {
                return;
            }

            orderLine.Quantity_Invoiced = (orderLine.Quantity_Invoiced ?? 0m) + quantity;
            orderLine.Qty_Shipped_Not_Invoiced =
                Math.Max((orderLine.Qty_Shipped_Not_Invoiced ?? 0m) - quantity, 0m);
            orderLine.Qty_to_Invoice = orderLine.Qty_Shipped_Not_Invoiced;
        }

        private async Task<List<SalesShipmentLine>> LockShipmentLinesAsync(List<SalesInvoiceLine> invoiceLines)
        {
            var locked = new List<SalesShipmentLine>();

            var shipmentNos = invoiceLines
                .Where(l => !string.IsNullOrWhiteSpace(l.Shipment_No))
                .Select(l => l.Shipment_No!)
                .Distinct()
                .ToList();

            foreach (var shipmentNo in shipmentNos)
            {
                locked.AddRange(await _context.SalesShipmentLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Sales_Shipment_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Shipment_No = {shipmentNo}")
                    .ToListAsync());
            }

            return locked;
        }

        private async Task<List<SalesInvoiceLine>> LockOrderLinesAsync(
            List<SalesInvoiceLine> invoiceLines, List<SalesShipmentLine> shipmentLines)
        {
            var locked = new List<SalesInvoiceLine>();

            // An invoice line names its order directly; a line billed from a shipment reaches
            // the order through that shipment.
            var orderNos = invoiceLines
                .Select(l => l.Order_No)
                .Concat(shipmentLines.Select(s => s.Order_No))
                .Where(no => !string.IsNullOrWhiteSpace(no))
                .Select(no => no!)
                .Distinct()
                .ToList();

            foreach (var orderNo in orderNos)
            {
                locked.AddRange(await _context.SalesInvoiceLines
                    .FromSqlInterpolated($@"
                        SELECT * FROM dbo.Sales_Invoice_Line WITH (UPDLOCK, ROWLOCK)
                        WHERE Document_Type = {"Order"} AND Document_No = {orderNo}")
                    .ToListAsync());
            }

            return locked;
        }

        /// <summary>
        /// An order with nothing left to ship or invoice has nothing left to track, so it goes
        /// in the same transaction as the invoice that finished it - the same way the invoice
        /// draft itself does. Orders still carrying something open only get their status
        /// refreshed.
        /// </summary>
        private async Task CloseFinishedOrdersAsync(List<SalesInvoiceLine> orderLines)
        {
            foreach (var orderNo in orderLines.Select(o => o.Document_No).Distinct().ToList())
            {
                var linesOfOrder = orderLines.Where(o => o.Document_No == orderNo).ToList();

                var orderHeader = await _context.SalesInvoiceHeaders
                    .FirstOrDefaultAsync(h => h.Document_Type == "Order" && h.Document_No == orderNo);

                if (orderHeader == null)
                {
                    continue;
                }

                if (linesOfOrder.All(IsOrderLineFinished))
                {
                    _context.SalesInvoiceLines.RemoveRange(linesOfOrder);
                    _context.SalesInvoiceHeaders.Remove(orderHeader);
                }
                else
                {
                    orderHeader.Status = SalesShipmentPostingService.DeriveOrderStatus(linesOfOrder);
                }
            }
        }

        private static bool IsOrderLineFinished(SalesInvoiceLine line)
        {
            var quantity = line.Quantity ?? 0m;
            var invoiced = line.Quantity_Invoiced ?? 0m;

            if (!SalesShipmentPostingService.IsShippableType(line.Type))
            {
                return invoiced >= quantity;
            }

            return (line.Quantity_Shipped ?? 0m) >= quantity && invoiced >= quantity;
        }

    }
}
