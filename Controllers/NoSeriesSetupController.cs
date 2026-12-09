using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    [HasPermission(Permissions.SetupGeneralView)]
    public class NoSeriesSetupController : Controller
    {
        private readonly CardisDbContext _context;

        public NoSeriesSetupController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var assignments = await _context.NoSeriesSetups
                .ToDictionaryAsync(s => s.RegisterCode, s => s.NoSeriesCode);

            var sections = NoSeriesRegisters.All
                .GroupBy(r => r.Section)
                .Select(g => new NoSeriesSectionViewModel
                {
                    Section = g.Key,
                    Rows = g.Select(r => new NoSeriesRowViewModel
                    {
                        RegisterCode = r.Code,
                        Name = r.Name,
                        NoSeriesCode = assignments.TryGetValue(r.Code, out var code) ? code : null
                    }).ToList()
                })
                .ToList();

            await PopulateNoSeriesListAsync();

            return View(sections);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupGeneralEdit)]
        public async Task<IActionResult> Update(string registerCode, string? noSeriesCode)
        {
            var row = await _context.NoSeriesSetups
                .FirstOrDefaultAsync(s => s.RegisterCode == registerCode);

            if (row == null)
            {
                row = new NoSeriesSetup { RegisterCode = registerCode };
                _context.NoSeriesSetups.Add(row);
            }

            row.NoSeriesCode = string.IsNullOrWhiteSpace(noSeriesCode) ? null : noSeriesCode;

            await _context.SaveChangesAsync();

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
