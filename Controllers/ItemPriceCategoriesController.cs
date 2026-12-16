using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Sklad: the price categories of the manufacturer's catalogue. Short enough
    /// to edit as one grid, the same way the number series page works.
    /// </summary>
    [HasPermission(Permissions.SetupInventoryView)]
    public class ItemPriceCategoriesController : Controller
    {
        private readonly CardisDbContext _context;

        public ItemPriceCategoriesController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var categories = await _context.ItemPriceCategories
                .OrderBy(c => c.Code)
                .ToListAsync();

            return View(categories);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupInventoryEdit)]
        public async Task<IActionResult> Create(string code, string? description)
        {
            if (!string.IsNullOrWhiteSpace(code)
                && !await _context.ItemPriceCategories.AnyAsync(c => c.Code == code))
            {
                _context.ItemPriceCategories.Add(new ItemPriceCategory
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
        [HasPermission(Permissions.SetupInventoryEdit)]
        public async Task<IActionResult> Update(string code, string? description)
        {
            var category = await _context.ItemPriceCategories.FirstOrDefaultAsync(c => c.Code == code);

            if (category != null)
            {
                category.Description = description;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupInventoryEdit)]
        public async Task<IActionResult> Delete(string code)
        {
            var category = await _context.ItemPriceCategories.FirstOrDefaultAsync(c => c.Code == code);

            if (category != null)
            {
                // There are no foreign keys here by project convention, so a category still
                // used by a price row is refused in code rather than by the database.
                var inUse = await _context.ItemMasterPrices.AnyAsync(p => p.Item_Price_Category == code)
                    || await _context.ItemSalesPriceCalcs.AnyAsync(r => r.Item_Price_Category == code)
                    || await _context.ItemFilePriceCalcs.AnyAsync(r => r.Item_Price_Category == code);

                if (inUse)
                {
                    TempData["Error"] =
                        $"Kategorii {code} nelze smazat, je použitá v ceníku nebo v cenových pravidlech.";
                }
                else
                {
                    _context.ItemPriceCategories.Remove(category);

                    await _context.SaveChangesAsync();
                }
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
