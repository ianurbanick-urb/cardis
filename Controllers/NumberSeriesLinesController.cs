using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;

namespace CARDIS.Controllers
{
    [HasPermission(Permissions.SetupGeneralEdit)]
    public class NumberSeriesLinesController : Controller
    {
        private readonly CardisDbContext _context;

        public NumberSeriesLinesController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(string seriesCode)
        {
            var series = await _context.NumberSeries
                .FirstOrDefaultAsync(s => s.Code == seriesCode);

            if (series == null)
            {
                return NotFound();
            }

            var lines = await _context.NumberSeriesLines
                .Where(l => l.SeriesCode == seriesCode)
                .OrderBy(l => l.StartingDate)
                .ToListAsync();

            ViewBag.Series = series;

            return View(lines);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string seriesCode, DateOnly? startingDate, string startingNo, string? endingNo, int incrementByNo)
        {
            if (!string.IsNullOrWhiteSpace(seriesCode) && !string.IsNullOrWhiteSpace(startingNo))
            {
                _context.NumberSeriesLines.Add(new NumberSeriesLine
                {
                    SeriesCode = seriesCode,
                    StartingDate = startingDate,
                    StartingNo = startingNo,
                    EndingNo = endingNo,
                    IncrementByNo = incrementByNo == 0 ? 1 : incrementByNo
                });

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { seriesCode });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(int id, string seriesCode, DateOnly? startingDate, string startingNo, string? endingNo, string? lastNoUsed, int incrementByNo)
        {
            var line = await _context.NumberSeriesLines.FirstOrDefaultAsync(l => l.ID == id);

            if (line != null)
            {
                line.StartingDate = startingDate;
                line.StartingNo = startingNo;
                line.EndingNo = endingNo;
                line.LastNoUsed = string.IsNullOrWhiteSpace(lastNoUsed) ? null : lastNoUsed;
                line.IncrementByNo = incrementByNo;

                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { seriesCode });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id, string seriesCode)
        {
            var line = await _context.NumberSeriesLines.FirstOrDefaultAsync(l => l.ID == id);

            if (line != null)
            {
                _context.NumberSeriesLines.Remove(line);
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(Index), new { seriesCode });
        }
    }
}
