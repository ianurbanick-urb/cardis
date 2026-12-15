using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Nákup: the worksheets themselves, as one grid.
    ///
    /// Every location gets one without anybody asking, so this page exists for the cases that
    /// are not the default: renaming one, pointing it at a different order type, or keeping a
    /// second worksheet beside it.
    /// </summary>
    [HasPermission(Permissions.PurchaseWorksheetEdit)]
    public class RequirementWorksheetsController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IRequirementWorksheetService _worksheets;

        public RequirementWorksheetsController(
            CardisDbContext context,
            ICurrentUserService currentUser,
            IRequirementWorksheetService worksheets)
        {
            _context = context;
            _currentUser = currentUser;
            _worksheets = worksheets;
        }

        public async Task<IActionResult> Index()
        {
            await _worksheets.EnsureAllDefaultWorksheetsAsync();

            ViewBag.OrderTypes = await _context.PurchOrderTypes
                .AsNoTracking()
                .OrderBy(t => t.Code)
                .ToListAsync();

            ViewBag.LineCounts = await _context.RequirementWorksheetLines
                .AsNoTracking()
                .GroupBy(l => l.Worksheet_Code)
                .Select(g => new { Code = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Code, x => x.Count);

            // The same rule the worksheet page follows, and for a harder reason: the location
            // field is a lookup that offers only the user's own locations, so a row for
            // somebody else's warehouse could be shown but never saved.
            var worksheets = await AllowedQuery()
                .OrderBy(w => w.Code)
                .ToListAsync();

            return View(worksheets);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            string code, string? description, string? locationCode, string? defaultOrderType)
        {
            var trimmed = (code ?? "").Trim();

            if (trimmed.Length == 0)
            {
                TempData["Error"] = "Kód sešitu je povinný.";

                return RedirectToAction(nameof(Index));
            }

            if (await _context.RequirementWorksheets.AnyAsync(w => w.Code == trimmed))
            {
                TempData["Error"] = $"Sešit {trimmed} už existuje.";

                return RedirectToAction(nameof(Index));
            }

            var location = await ResolveLocationAsync(locationCode);

            if (location.Error != null)
            {
                TempData["Error"] = location.Error;

                return RedirectToAction(nameof(Index));
            }

            var type = await ResolveOrderTypeAsync(defaultOrderType);

            if (type.Error != null)
            {
                TempData["Error"] = type.Error;

                return RedirectToAction(nameof(Index));
            }

            _context.RequirementWorksheets.Add(new RequirementWorksheet
            {
                Code = trimmed,
                Description = description,
                Location_Code = location.Code,
                Default_Order_Type = type.Code
            });

            await _context.SaveChangesAsync();

            TempData["Result"] = $"Sešit {trimmed} založen.";

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(
            string code, string? description, string? locationCode, string? defaultOrderType)
        {
            var worksheet = await AllowedQuery().FirstOrDefaultAsync(w => w.Code == code);

            if (worksheet == null)
            {
                return NotFound();
            }

            var location = await ResolveLocationAsync(locationCode);

            if (location.Error != null)
            {
                TempData["Error"] = location.Error;

                return RedirectToAction(nameof(Index));
            }

            var type = await ResolveOrderTypeAsync(defaultOrderType);

            if (type.Error != null)
            {
                TempData["Error"] = type.Error;

                return RedirectToAction(nameof(Index));
            }

            worksheet.Description = description;
            worksheet.Location_Code = location.Code;
            worksheet.Default_Order_Type = type.Code;

            await _context.SaveChangesAsync();

            TempData["Result"] = $"Sešit {code} uložen.";

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string code)
        {
            var worksheet = await AllowedQuery().FirstOrDefaultAsync(w => w.Code == code);

            if (worksheet == null)
            {
                return RedirectToAction(nameof(Index));
            }

            // No foreign keys by project convention: a worksheet somebody's requirements are
            // sitting in is refused here rather than by the database.
            if (await _context.RequirementWorksheetLines.AnyAsync(l => l.Worksheet_Code == code))
            {
                TempData["Error"] = $"Sešit {code} nelze smazat, má řádky.";

                return RedirectToAction(nameof(Index));
            }

            _context.RequirementWorksheets.Remove(worksheet);

            await _context.SaveChangesAsync();

            TempData["Result"] = $"Sešit {code} smazán.";

            return RedirectToAction(nameof(Index));
        }

        /// <summary>The worksheets this user may edit; every action starts here.</summary>
        private IQueryable<RequirementWorksheet> AllowedQuery()
        {
            var query = _context.RequirementWorksheets.AsQueryable();

            if (_currentUser.HasPermission(Permissions.DataAllBranches))
            {
                return query;
            }

            var locations = _currentUser.GetLocationCodes();

            return query.Where(w => w.Location_Code != null && locations.Contains(w.Location_Code));
        }

        private async Task<(string? Code, string? Error)> ResolveLocationAsync(string? typed)
        {
            var (isKnown, found) = await this.ResolveAsync("Location", typed);

            return isKnown
                ? (found, null)
                : (null, $"Lokace '{typed}' není v číselníku Lokace.");
        }

        private async Task<(string? Code, string? Error)> ResolveOrderTypeAsync(string? typed)
        {
            var type = (typed ?? "").Trim();

            if (type.Length == 0)
            {
                return (null, null);
            }

            return await _context.PurchOrderTypes.AnyAsync(t => t.Code == type)
                ? (type, null)
                : (null, $"Typ objednávky '{type}' není v číselníku.");
        }
    }
}
