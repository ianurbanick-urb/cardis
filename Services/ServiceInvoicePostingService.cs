using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// Posts a Service Invoice or Service Credit Memo, built from the same template as
    /// <see cref="SalesInvoicePostingService"/>: revenue per line to the Sales Account from
    /// General Posting Setup, VAT per VAT Posting Setup, cost of parts out of inventory via
    /// FIFO, and the total against the customer's Receivables Account.
    ///
    /// Two things differ from the sales side, both because of what a service document is:
    /// there is no Vehicle line type (the serviced vehicle is <see cref="ServiceHeader.VIN"/>
    /// on the header and is not being sold, so nothing marks it Sold), and the GL entries are
    /// stamped "Service Invoice" / "Service Credit Memo".
    /// </summary>
    public class ServiceInvoicePostingService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IReservationService _reservations;

        public ServiceInvoicePostingService(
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
            var header = await _context.ServiceHeaders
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

            var lines = await _context.ServiceLines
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

                    if (line.Type == "Item")
                    {
                        decimal costAmount;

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
                                // The part comes back from the customer - put it into stock as a
                                // fresh open layer. There is no link back to the original service
                                // document here, so the only cost basis available is the Item's
                                // static Unit_Cost (same fallback the non-Inventory branch below
                                // already uses).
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
                            else
                            {
                                // No reservedFor: a service line cannot reserve yet, so parts
                                // issued to a job may only come out of free stock - never out
                                // of what a sales order has been promised.
                                var (success, errorMessage, totalCost) = await InventoryFifoConsumer.ConsumeAsync(
                                    _context, "Sale", line.No_!, line.Location_Code!, quantity, documentNo, postingDate,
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

                _context.PostedServiceHeaders.Add(new PostedServiceHeader
                {
                    Document_No = header.Document_No,
                    Document_Type = header.Document_Type,
                    Posting_Date = header.Posting_Date,
                    Document_Date = header.Document_Date,
                    Due_Date = header.Due_Date,
                    Customer_No = header.Customer_No,
                    Sell_to_Customer_Name = header.Sell_to_Customer_Name,
                    VIN = header.VIN,
                    General_Group_Code = header.General_Group_Code,
                    VAT_Group_Code = header.VAT_Group_Code,
                    Currency_Code = header.Currency_Code,
                    Amount = header.Amount,
                    Amount_Including_VAT = header.Amount_Including_VAT,
                    Posted_At = DateTime.Now,
                    Posted_By = null,
                    Branch_ID = header.Branch_ID,
                    Location_Code = header.Location_Code
                });

                foreach (var line in lines)
                {
                    _context.PostedServiceLines.Add(new PostedServiceLine
                    {
                        Document_No = line.Document_No,
                        Line_No = line.Line_No,
                        Type = line.Type,
                        No_ = line.No_,
                        Description = line.Description,
                        Unit_of_Measure = line.Unit_of_Measure,
                        Location_Code = line.Location_Code,
                        Quantity = line.Quantity,
                        Unit_Price = line.Unit_Price,
                        Product_Group_Code = line.Product_Group_Code,
                        Line_Amount = line.Line_Amount,
                        VAT_Percent = line.VAT_Percent,
                        Amount_Including_VAT = line.Amount_Including_VAT
                            ?? (line.Line_Amount.HasValue
                                ? line.Line_Amount * (1 + (line.VAT_Percent ?? 0m) / 100m)
                                : null)
                    });
                }

                foreach (var entry in entries)
                {
                    entry.Document_No = documentNo;
                    entry.Document_Type = isCreditMemo ? "Service Credit Memo" : "Service Invoice";
                    entry.Posting_Date = postingDate;
                    entry.Branch_ID = header.Branch_ID;
                    entry.Location_Code = header.Location_Code;
                    _context.GLEntries.Add(entry);
                }

                _context.ServiceLines.RemoveRange(lines);
                _context.ServiceHeaders.Remove(header);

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
    }
}
