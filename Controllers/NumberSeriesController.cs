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

            if (series != null)
            {
                var inUse = await _context.BranchNoSeriesSetups.AnyAsync(s => s.No_Series_Code == code)
                    || await _context.NumberSeriesLines.AnyAsync(l => l.SeriesCode == code);

                if (!inUse)
                {
                    _context.NumberSeries.Remove(series);
                    await _context.SaveChangesAsync();
                }
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
