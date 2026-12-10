using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Cenotvorba: why an order was placed. A short code table, edited as one grid.
    /// </summary>
    [HasPermission(Permissions.SetupPricingView)]
    public class PurchOrderTypesController : Controller
    {
        private readonly CardisDbContext _context;

        public PurchOrderTypesController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var types = await _context.PurchOrderTypes.OrderBy(t => t.Code).ToListAsync();

            return View(types);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Create(string code, string? description)
        {
            if (!string.IsNullOrWhiteSpace(code)
                && !await _context.PurchOrderTypes.AnyAsync(t => t.Code == code))
            {
                _context.PurchOrderTypes.Add(new PurchOrderType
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
            var type = await _context.PurchOrderTypes.FirstOrDefaultAsync(t => t.Code == code);

            if (type != null)
            {
                type.Description = description;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupPricingEdit)]
        public async Task<IActionResult> Delete(string code)
        {
            var type = await _context.PurchOrderTypes.FirstOrDefaultAsync(t => t.Code == code);

            if (type == null)
            {
                return RedirectToAction(nameof(Index));
            }

            // No foreign keys by project convention: a type a rule still names is refused
            // here rather than by the database.
            if (await _context.ItemSalesPriceCalcs.AnyAsync(r => r.Purch_Order_Type == code))
            {
                TempData["Error"] = $"Typ {code} nelze smazat, je použitý v cenových pravidlech.";
            }
            else
            {
                _context.PurchOrderTypes.Remove(type);

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
