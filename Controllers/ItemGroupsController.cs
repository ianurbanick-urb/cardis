using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Cenotvorba: the bands of parts a make's price rules are written for. The
    /// page works one make at a time, because the same letters mean different things at
    /// BMW and at Mercedes-Benz and a mixed list would invite picking the wrong one.
    /// </summary>
    [HasPermission(Permissions.SetupPricingView)]
    public class ItemGroupsController : Controller
    {
        private readonly CardisDbContext _context;

        public ItemGroupsController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(string? make)
        {
            var makes = await _context.Makes.OrderBy(m => m.Code).Select(m => m.Code).ToListAsync();

            // Opening the page on nothing would say less than opening it on the first make.
            var selected = string.IsNullOrWhiteSpace(make) ? makes.FirstOrDefault() : make.Trim();

            ViewBag.Makes = makes;
            ViewBag.SelectedMake = selected;

            var groups = string.IsNullOrWhiteSpace(selected)
                ? new List<ItemGroup>()
                : await _context.ItemGroups
                    .Where(g => g.Make_Code == selected)
                    .OrderBy(g => g.Code)
                    .ToListAsync();

            return View(groups);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Create(string make, string code, string? description)
        {
            if (!string.IsNullOrWhiteSpace(make)
                && !string.IsNullOrWhiteSpace(code)
                && !await _context.ItemGroups.AnyAsync(g => g.Make_Code == make && g.Code == code))
            {
                _context.ItemGroups.Add(new ItemGroup
                {
                    Make_Code = make.Trim(),
                    Code = code.Trim(),
                    Description = description
                });

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { make });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Update(string make, string code, string? description)
        {
            var group = await _context.ItemGroups
                .FirstOrDefaultAsync(g => g.Make_Code == make && g.Code == code);

            if (group != null)
            {
                group.Description = description;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { make });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Delete(string make, string code)
        {
            var group = await _context.ItemGroups
                .FirstOrDefaultAsync(g => g.Make_Code == make && g.Code == code);

            if (group == null)
            {
                return RedirectToAction(nameof(Index), new { make });
            }

            // No foreign keys by project convention. A group still named by a rule or
            // carried by an item is refused here.
            var inUse = await _context.ItemFilePriceCalcs
                    .AnyAsync(r => r.Make_Code == make && r.Item_Group == code)
                || await _context.ItemSalesPriceCalcs
                    .AnyAsync(r => r.Make_Code == make && r.Item_Group == code)
                || await _context.Items
                    .AnyAsync(i => i.Make_Code == make && i.Item_Group == code)
                || await _context.ItemMasters
                    .AnyAsync(m => m.Make_Code == make && m.Item_Group == code);

            if (inUse)
            {
                TempData["Error"] = $"Skupinu {code} nelze smazat, je použitá u zboží nebo v pravidlech.";
            }
            else
            {
                _context.ItemGroups.Remove(group);

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { make });
        }
    }
}
