using CARDIS.Authorization;
using CARDIS.Data;

using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Matice nastavení účtování: which G/L account each combination of general group
    /// and product group posts to. One grid, edited in place like the other code tables.
    ///
    /// The matrix existed in the database long before it had a page - it was seeded and then
    /// only ever read. It gets one now because Adjusted_Cost_Account has to be choosable:
    /// where a price difference lands is an accounting decision, not something to be settled
    /// by whoever last ran a script.
    /// </summary>
    [HasPermission(Permissions.SetupGeneralView)]
    public class GeneralPostingSetupsController : Controller
    {
        private readonly CardisDbContext _context;

        public GeneralPostingSetupsController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var rows = await _context.GeneralPostingSetups
                .OrderBy(g => g.General_Group_Code)
                .ThenBy(g => g.Product_Group_Code)
                .ToListAsync();

            ViewBag.GeneralGroups = await _context.GeneralGroups.OrderBy(g => g.Code).ToListAsync();
            ViewBag.ProductGroups = await _context.ProductGroups.OrderBy(g => g.Code).ToListAsync();

            return View(rows);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupGeneralEdit)]
        public async Task<IActionResult> Create(string generalGroupCode, string productGroupCode,
            string? salesAccount, string? salesCreditMemoAccount, string? cogsAccount,
            string? inventoryAccount, string? purchaseAccount, string? roundingAccount,
            string? adjustedCostAccount)
        {
            if (string.IsNullOrWhiteSpace(generalGroupCode) || string.IsNullOrWhiteSpace(productGroupCode))
            {
                TempData["Error"] = "Kombinace musí mít obě skupiny.";
                return RedirectToAction(nameof(Index));
            }

            if (await _context.GeneralPostingSetups.AnyAsync(g =>
                    g.General_Group_Code == generalGroupCode && g.Product_Group_Code == productGroupCode))
            {
                TempData["Error"] = $"Kombinace {generalGroupCode} × {productGroupCode} už v matici je.";
                return RedirectToAction(nameof(Index));
            }

            var accounts = new[]
            {
                salesAccount, salesCreditMemoAccount, cogsAccount,
                inventoryAccount, purchaseAccount, roundingAccount, adjustedCostAccount
            };

            var unknown = await FirstUnknownAccountAsync(accounts);

            if (unknown != null)
            {
                TempData["Error"] = $"Účet '{unknown}' není v účtové osnově.";
                return RedirectToAction(nameof(Index));
            }

            _context.GeneralPostingSetups.Add(new GeneralPostingSetup
            {
                General_Group_Code = generalGroupCode,
                Product_Group_Code = productGroupCode,
                Sales_Account = Blank(salesAccount),
                Sales_Credit_Memo_Account = Blank(salesCreditMemoAccount),
                COGS_Account = Blank(cogsAccount),
                Inventory_Account = Blank(inventoryAccount),
                Purchase_Account = Blank(purchaseAccount),
                Rounding_Account = Blank(roundingAccount),

                // A new row that says nothing about price differences sends them where the
                // purchase itself went. Silently leaving it empty would only surface later,
                // as a refused invoice.
                Adjusted_Cost_Account = Blank(adjustedCostAccount) ?? Blank(inventoryAccount)
            });

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupGeneralEdit)]
        public async Task<IActionResult> Update(string generalGroupCode, string productGroupCode,
            string? salesAccount, string? salesCreditMemoAccount, string? cogsAccount,
            string? inventoryAccount, string? purchaseAccount, string? roundingAccount,
            string? adjustedCostAccount)
        {
            var row = await _context.GeneralPostingSetups.FirstOrDefaultAsync(g =>
                g.General_Group_Code == generalGroupCode && g.Product_Group_Code == productGroupCode);

            if (row == null)
            {
                return RedirectToAction(nameof(Index));
            }

            var accounts = new[]
            {
                salesAccount, salesCreditMemoAccount, cogsAccount,
                inventoryAccount, purchaseAccount, roundingAccount, adjustedCostAccount
            };

            var unknown = await FirstUnknownAccountAsync(accounts);

            if (unknown != null)
            {
                TempData["Error"] = $"Účet '{unknown}' není v účtové osnově.";
                return RedirectToAction(nameof(Index));
            }

            row.Sales_Account = Blank(salesAccount);
            row.Sales_Credit_Memo_Account = Blank(salesCreditMemoAccount);
            row.COGS_Account = Blank(cogsAccount);
            row.Inventory_Account = Blank(inventoryAccount);
            row.Purchase_Account = Blank(purchaseAccount);
            row.Rounding_Account = Blank(roundingAccount);

            // Cleared on purpose stays cleared. Only a brand-new row gets the inventory
            // account as a starting point; filling it back in here would mean a combination
            // could never be told "no automatic account, decide each time".
            row.Adjusted_Cost_Account = Blank(adjustedCostAccount);

            await _context.SaveChangesAsync();

            TempData["Notice"] = $"Kombinace {generalGroupCode} × {productGroupCode} uložena.";

            return RedirectToAction(nameof(Index));
        }

        private static string? Blank(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        /// <summary>
        /// The first account named that the chart of accounts does not hold, or null when they
        /// are all known. An account typed by hand into the matrix is a posting that will fail
        /// much later, on a document, in front of someone who did not type it.
        /// </summary>
        private async Task<string?> FirstUnknownAccountAsync(IEnumerable<string?> accounts)
        {
            foreach (var account in accounts.Select(Blank).Where(a => a != null).Distinct())
            {
                if (!await _context.ChartOfAccounts.AnyAsync(a => a.Account_No == account))
                {
                    return account;
                }
            }

            return null;
        }
    }
}
