using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Sklad: the units goods are counted in. One editable grid, like the other
    /// short code tables.
    /// </summary>
    [HasPermission(Permissions.SetupInventoryView)]
    public class UnitsOfMeasureController : Controller
    {
        private readonly CardisDbContext _context;

        public UnitsOfMeasureController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var units = await _context.UnitsOfMeasure
                .OrderBy(u => u.Code)
                .ToListAsync();

            return View(units);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupInventoryEdit)]
        public async Task<IActionResult> Create(string code, string? description)
        {
            if (!string.IsNullOrWhiteSpace(code)
                && !await _context.UnitsOfMeasure.AnyAsync(u => u.Code == code))
            {
                _context.UnitsOfMeasure.Add(new UnitOfMeasure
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
            var unit = await _context.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Code == code);

            if (unit != null)
            {
                unit.Description = description;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupInventoryEdit)]
        public async Task<IActionResult> Delete(string code)
        {
            var unit = await _context.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Code == code);

            if (unit != null)
            {
                // The unit is copied onto every line that sells or buys in it, so a unit
                // that no card names any more can still be the one a document is written in.
                var inUse = await _context.ItemMasters.AnyAsync(m => m.Base_Unit_of_Measure == code)
                    || await _context.Items.AnyAsync(i => i.Base_Unit_of_Measure == code)
                    || await _context.SalesInvoiceLines.AnyAsync(l => l.Unit_of_Measure == code)
                    || await _context.PurchaseLines.AnyAsync(l => l.Unit_of_Measure == code)
                    || await _context.ServiceLines.AnyAsync(l => l.Unit_of_Measure == code)
                    || await _context.PostedServiceLines.AnyAsync(l => l.Unit_of_Measure == code)
                    || await _context.SalesShipmentLines.AnyAsync(l => l.Unit_of_Measure == code)
                    || await _context.PurchaseReceiptLines.AnyAsync(l => l.Unit_of_Measure == code)
                    || await _context.RequirementWorksheetLines.AnyAsync(l => l.Unit_of_Measure == code);

                if (inUse)
                {
                    TempData["Error"] =
                        $"Jednotku {code} nelze smazat, je použitá u zboží nebo na dokladech.";
                }
                else
                {
                    _context.UnitsOfMeasure.Remove(unit);

                    await _context.SaveChangesAsync();
                }
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
