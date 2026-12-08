using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public class PurchaseInvoicePostingService
    {
        private readonly CardisDbContext _context;

        public PurchaseInvoicePostingService(CardisDbContext context)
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

        public async Task<PostingResult> PostAsync(string documentType, string no)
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

            var vendor = await _context.Vendors.FirstOrDefaultAsync(v => v.No_ == vendorNo);

            if (string.IsNullOrWhiteSpace(vendor?.VendorPostingGroup))
            {
                return new PostingResult(false, $"Dodavatel '{vendorNo}' nemá nastavenou Vendor Posting Group.");
            }

            var vendorPostingGroup = await _context.VendorPostingGroups
                .FirstOrDefaultAsync(g => g.Code == vendor.VendorPostingGroup);

            var payablesAccount = vendorPostingGroup?.Payables_Account;

            if (string.IsNullOrWhiteSpace(payablesAccount))
            {
                return new PostingResult(false,
                    $"Vendor Posting Group '{vendor.VendorPostingGroup}' nemá vyplněný Payables Account.");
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

                foreach (var line in lines)
                {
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
                                var (success, errorMessage, _) = await InventoryFifoConsumer.ConsumeAsync(
                                    _context, "Purchase Return", line.No_!, line.Location_Code!, quantity, no, postingDate);

                                if (!success)
                                {
                                    return new PostingResult(false, errorMessage);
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
                                    Is_Open = true
                                });
                            }
                        }
                    }

                    if (lineAmount != 0m)
                    {
                        entries.Add(new GLEntry
                        {
                            Account_No = debitAccount!,
                            Debit_Amount = lineAmount,
                            Description = $"{line.Type} {line.No_} - {line.Description}"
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
                    Posting_Date = header.Posting_Date,
                    Document_Date = header.Document_Date,
                    Due_Date = header.Due_Date,
                    Vendor_Invoice_No = header.Vendor_Invoice_No,
                    Currency_Code = header.Currency_Code,
                    General_Group_Code = header.General_Group_Code,
                    VAT_Group_Code = header.VAT_Group_Code,
                    Amount = header.Amount,
                    Amount_Including_VAT = header.Amount_Including_VAT,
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
                        VAT_Percent = line.VAT_Percent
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
                    _context.GLEntries.Add(entry);
                }

                _context.ItemLedgerEntries.AddRange(itemLedgerEntries);

                _context.PurchaseLines.RemoveRange(lines);
                _context.PurchaseHeaders.Remove(header);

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
    }
}
