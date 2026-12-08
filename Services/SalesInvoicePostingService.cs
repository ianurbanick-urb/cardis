using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public record PostingResult(bool Success, string? ErrorMessage);

    public class SalesInvoicePostingService
    {
        private readonly CardisDbContext _context;

        public SalesInvoicePostingService(CardisDbContext context)
        {
            _context = context;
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

            if (header.Document_Type != "Invoice")
            {
                return new PostingResult(false, "Lze zaúčtovat pouze doklady typu Invoice.");
            }

            var lines = await _context.SalesInvoiceLines
                .Where(l => l.Document_Type == documentType && l.Document_No == documentNo)
                .OrderBy(l => l.Line_No)
                .ToListAsync();

            if (lines.Count == 0)
            {
                return new PostingResult(false, "Doklad nemá žádné řádky.");
            }

            string? receivablesAccount = null;

            if (!string.IsNullOrWhiteSpace(header.Customer_No))
            {
                var customer = await _context.Customers.FirstOrDefaultAsync(c => c.CustomerNo == header.Customer_No);

                if (!string.IsNullOrWhiteSpace(customer?.CustomerPostingGroup))
                {
                    var custPostingGroup = await _context.CustomerPostingGroups
                        .FirstOrDefaultAsync(g => g.Code == customer.CustomerPostingGroup);

                    receivablesAccount = custPostingGroup?.Receivables_Account;
                }
            }

            if (string.IsNullOrWhiteSpace(receivablesAccount))
            {
                return new PostingResult(false,
                    $"Zákazník '{header.Customer_No}' nemá (přes Customer Posting Group) nastavený Receivables Account.");
            }

            var postingDate = header.Posting_Date ?? DateOnly.FromDateTime(DateTime.Today);

            // Opened before line processing (not just before the final writes) because FIFO
            // inventory consumption below needs to run - and lock open layers - inside the
            // same transaction that the rest of the posting commits/rolls back with.
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                var entries = new List<GLEntry>();

                foreach (var line in lines)
                {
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

                                var (success, errorMessage, totalCost) = await ConsumeInventoryFifoAsync(
                                    line.No_!, line.Location_Code!, quantity, documentNo, postingDate);

                                if (!success)
                                {
                                    return new PostingResult(false, errorMessage);
                                }

                                costAmount = totalCost;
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
                }

                entries.Add(new GLEntry
                {
                    Account_No = receivablesAccount,
                    Debit_Amount = header.Amount_Including_VAT ?? 0m,
                    Description = $"Pohledávka - {header.Customer_No} - {documentNo}"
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

                _context.PostedSalesInvoiceHeaders.Add(new PostedSalesInvoiceHeader
                {
                    Document_No = header.Document_No,
                    Posting_Date = header.Posting_Date,
                    Customer_No = header.Customer_No,
                    General_Group_Code = header.General_Group_Code,
                    VAT_Group_Code = header.VAT_Group_Code,
                    Currency_Code = header.Currency_Code,
                    Amount = header.Amount,
                    Amount_Including_VAT = header.Amount_Including_VAT,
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
                        Product_Group_Code = line.Product_Group_Code,
                        Line_Amount = line.Line_Amount,
                        VAT_Percent = line.VAT_Percent
                    });

                    if (line.Type == "Vehicle" && !string.IsNullOrWhiteSpace(line.No_))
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
                    entry.Document_Type = "Sales Invoice";
                    entry.Posting_Date = postingDate;
                    _context.GLEntries.Add(entry);
                }

                _context.SalesInvoiceLines.RemoveRange(lines);
                _context.SalesInvoiceHeaders.Remove(header);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new PostingResult(true, null);
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return new PostingResult(false, $"Zaúčtování selhalo, transakce byla vrácena zpět: {ex.Message}");
            }
        }

        /// <summary>
        /// Consumes <paramref name="quantityToConsume"/> units of <paramref name="itemNo"/> at
        /// <paramref name="locationCode"/> FIFO-wise from open Item_Ledger_Entry layers (oldest
        /// Posting_Date/Entry_No first), locking the candidate rows with UPDLOCK so two
        /// concurrent postings cannot both consume the same stock. Must be called inside an
        /// already-open transaction.
        /// </summary>
        private async Task<(bool Success, string? ErrorMessage, decimal TotalCost)> ConsumeInventoryFifoAsync(
            string itemNo, string locationCode, decimal quantityToConsume, string documentNo, DateOnly postingDate)
        {
            var layers = await _context.ItemLedgerEntries
                .FromSqlInterpolated($@"
                    SELECT * FROM Item_Ledger_Entry WITH (UPDLOCK, ROWLOCK)
                    WHERE Item_No = {itemNo} AND Location_Code = {locationCode} AND Is_Open = 1
                    ORDER BY Posting_Date, Entry_No")
                .ToListAsync();

            var availableQuantity = layers.Sum(l => l.Remaining_Quantity);

            if (availableQuantity < quantityToConsume)
            {
                return (false,
                    $"Nedostatek skladu pro položku '{itemNo}' na lokaci '{locationCode}': k dispozici {availableQuantity}, požadováno {quantityToConsume}.",
                    0m);
            }

            var remainingToConsume = quantityToConsume;
            var totalCost = 0m;
            var consumptions = new List<(ItemLedgerEntry Layer, decimal Quantity, decimal Cost)>();

            foreach (var layer in layers)
            {
                if (remainingToConsume <= 0m)
                {
                    break;
                }

                var consumeQty = Math.Min(layer.Remaining_Quantity, remainingToConsume);

                if (consumeQty <= 0m)
                {
                    continue;
                }

                var consumeCost = Math.Round(layer.Unit_Cost * consumeQty, 2);
                totalCost += consumeCost;
                layer.Remaining_Quantity -= consumeQty;

                if (layer.Remaining_Quantity <= 0m)
                {
                    layer.Remaining_Quantity = 0m;
                    layer.Is_Open = false;
                }

                consumptions.Add((layer, consumeQty, consumeCost));
                remainingToConsume -= consumeQty;
            }

            var outboundEntry = new ItemLedgerEntry
            {
                Entry_Type = "Sale",
                Item_No = itemNo,
                Location_Code = locationCode,
                Document_No = documentNo,
                Posting_Date = postingDate,
                Quantity = -quantityToConsume,
                Cost_Amount = -totalCost,
                Unit_Cost = quantityToConsume == 0m ? 0m : Math.Round(totalCost / quantityToConsume, 2),
                Remaining_Quantity = 0m,
                Is_Open = false
            };

            _context.ItemLedgerEntries.Add(outboundEntry);

            // Flushed immediately so the identity Entry_No is generated - Item_Application_Entry
            // rows below need the real value, not the default 0 of an unsaved entity.
            await _context.SaveChangesAsync();

            foreach (var (layer, quantity, cost) in consumptions)
            {
                _context.ItemApplicationEntries.Add(new ItemApplicationEntry
                {
                    Outbound_Entry_No = outboundEntry.Entry_No,
                    Inbound_Entry_No = layer.Entry_No,
                    Quantity = quantity,
                    Cost_Amount = cost
                });
            }

            return (true, null, totalCost);
        }
    }
}
