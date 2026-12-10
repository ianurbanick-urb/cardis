using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Cenotvorba: the price bands customers are put in. Short enough to edit as
    /// one grid, the same way the price categories page works.
    /// </summary>
    [HasPermission(Permissions.SetupPricingView)]
    public class ItemSalesPriceGroupsController : Controller
    {
        private readonly CardisDbContext _context;

        public ItemSalesPriceGroupsController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var groups = await _context.ItemSalesPriceGroups.OrderBy(g => g.Code).ToListAsync();

            return View(groups);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Create(string code, string? description)
        {
            if (!string.IsNullOrWhiteSpace(code)
                && !await _context.ItemSalesPriceGroups.AnyAsync(g => g.Code == code))
            {
                _context.ItemSalesPriceGroups.Add(new ItemSalesPriceGroup
                {
                    Code = code.Trim(),
                    Description = description
                });

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Update(string code, string? description)
        {
            var group = await _context.ItemSalesPriceGroups.FirstOrDefaultAsync(g => g.Code == code);

            if (group != null)
            {
                group.Description = description;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Delete(string code)
        {
            var group = await _context.ItemSalesPriceGroups.FirstOrDefaultAsync(g => g.Code == code);

            if (group == null)
            {
                return RedirectToAction(nameof(Index));
            }

            // No foreign keys here by project convention, so a group still in use is
            // refused in code. Both places that name one are checked.
            var onRules = await _context.ItemSalesPriceCalcs.AnyAsync(r => r.Item_Sales_Price_Group == code);
            var onCustomers = await _context.Customers.AnyAsync(c => c.ItemSalesPriceGroup == code);

            if (onRules || onCustomers)
            {
                TempData["Error"] = $"Skupinu {code} nelze smazat, je použitá "
                    + (onRules ? "v cenových pravidlech." : "u zákazníků.");
            }
            else
            {
                _context.ItemSalesPriceGroups.Remove(group);

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
