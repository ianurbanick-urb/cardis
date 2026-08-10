using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;

namespace CARDIS.Controllers
{
    public class NoSeriesSetupController : Controller
    {
        private readonly CardisDbContext _context;

        public NoSeriesSetupController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var rows = await _context.NoSeriesSetups
                .OrderBy(s => s.Branch_ID)
                .ThenBy(s => s.Location)
                .ThenBy(s => s.Document_Type)
                .ToListAsync();

            await PopulateNoSeriesListAsync();

            return View(rows);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string branchId, string location, string documentType, string? noSeries)
        {
            if (!string.IsNullOrWhiteSpace(branchId) && !string.IsNullOrWhiteSpace(location) && !string.IsNullOrWhiteSpace(documentType))
            {
                var exists = await _context.NoSeriesSetups.AnyAsync(s =>
                    s.Branch_ID == branchId && s.Location == location && s.Document_Type == documentType);

                if (!exists)
                {
                    _context.NoSeriesSetups.Add(new NoSeriesSetup
                    {
                        Branch_ID = branchId,
                        Location = location,
                        Document_Type = documentType,
                        No_Series = noSeries
                    });

                    await _context.SaveChangesAsync();
                }
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(string branchId, string location, string documentType, string? noSeries)
        {
            var row = await _context.NoSeriesSetups.FirstOrDefaultAsync(s =>
                s.Branch_ID == branchId && s.Location == location && s.Document_Type == documentType);

            if (row != null)
            {
                row.No_Series = noSeries;
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string branchId, string location, string documentType)
        {
            var row = await _context.NoSeriesSetups.FirstOrDefaultAsync(s =>
                s.Branch_ID == branchId && s.Location == location && s.Document_Type == documentType);

            if (row != null)
            {
                _context.NoSeriesSetups.Remove(row);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index));
        }

        private async Task PopulateNoSeriesListAsync()
        {
            ViewBag.NoSeriesList = await _context.NumberSeries
                .OrderBy(s => s.Code)
                .ToListAsync();
        }
    }
}
