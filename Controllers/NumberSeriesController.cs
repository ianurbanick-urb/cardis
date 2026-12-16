using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;

namespace CARDIS.Controllers
{
    [HasPermission(Permissions.SetupGeneralView)]
    public class NumberSeriesController : Controller
    {
        private readonly CardisDbContext _context;

        public NumberSeriesController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var series = await _context.NumberSeries
                .OrderBy(s => s.Code)
                .ToListAsync();

            return View(series);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupGeneralEdit)]
        public async Task<IActionResult> Create(string code, string? description, bool defaultNos, bool manualNos)
        {
            if (!string.IsNullOrWhiteSpace(code) && !await _context.NumberSeries.AnyAsync(s => s.Code == code))
            {
                _context.NumberSeries.Add(new NumberSeries
                {
                    Code = code,
                    Description = description,
                    DefaultNos = defaultNos,
                    ManualNos = manualNos
                });

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupGeneralEdit)]
        public async Task<IActionResult> Update(string code, string? description, bool defaultNos, bool manualNos)
        {
            var series = await _context.NumberSeries.FirstOrDefaultAsync(s => s.Code == code);

            if (series != null)
            {
                series.Description = description;
                series.DefaultNos = defaultNos;
                series.ManualNos = manualNos;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupGeneralEdit)]
        public async Task<IActionResult> Delete(string code)
        {
            var series = await _context.NumberSeries.FirstOrDefaultAsync(s => s.Code == code);

            if (series == null)
            {
                // A code nobody has is not a code that may go: silence here reads as "done".
                TempData["Error"] = $"Řada {code} neexistuje.";
            }
            else
            {
                var inUse = await _context.BranchNoSeriesSetups.AnyAsync(s => s.No_Series_Code == code)
                    || await _context.NumberSeriesLines.AnyAsync(l => l.SeriesCode == code);

                // No foreign keys by project convention, so a series still in use is refused
                // here - and said out loud: the button used to do nothing at all.
                if (inUse)
                {
                    TempData["Error"] =
                        $"Řadu {code} nelze smazat, je použitá v nastavení pobočky nebo má řádky.";
                }
                else
                {
                    _context.NumberSeries.Remove(series);
                    await _context.SaveChangesAsync();
                }
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
