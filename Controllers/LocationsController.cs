using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup → Sklad → Lokace.
    ///
    /// Locations themselves are seeded, not made here - they hang off a branch and are named
    /// in users, documents and number series, so inventing one from a web form would be a
    /// bigger decision than this page. What this page is for is the setup the locations now
    /// carry: which worksheet a requirement at this warehouse falls into.
    /// </summary>
    [HasPermission(Permissions.SetupInventoryView)]
    public class LocationsController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;
        private readonly IRequirementWorksheetService _worksheets;

        public LocationsController(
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
            // The same call the worksheet page makes, so the dropdown offers the location's
            // own worksheet even at a dealer where nobody has reserved anything yet.
            await _worksheets.EnsureAllDefaultWorksheetsAsync();

            return View(await BuildAsync());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupInventoryEdit)]
        public async Task<IActionResult> Update(
            string code, string? worksheetCodeStock, string? worksheetCodeUrgent)
        {
            var location = await _context.Locations.FirstOrDefaultAsync(l => l.Code == code);

            if (location == null)
            {
                TempData["Error"] = $"Lokace {code} neexistuje.";

                return RedirectToAction(nameof(Index));
            }

            var stock = await ResolveAsync(worksheetCodeStock, location, WorksheetKind.Stock);

            if (stock.Error != null)
            {
                TempData["Error"] = stock.Error;

                return RedirectToAction(nameof(Index));
            }

            var urgent = await ResolveAsync(worksheetCodeUrgent, location, WorksheetKind.Urgent);

            if (urgent.Error != null)
            {
                TempData["Error"] = urgent.Error;

                return RedirectToAction(nameof(Index));
            }

            if (stock.Code != null && urgent.Code != null
                && string.Equals(stock.Code, urgent.Code, StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] =
                    "Skladový a rychlý sešit nemůže být tentýž - rychlé díly by se nedaly odlišit "
                    + "od ostatních.";

                return RedirectToAction(nameof(Index));
            }

            location.Worksheet_Code_Stock = stock.Code;
            location.Worksheet_Code_Urgent = urgent.Code;

            await _context.SaveChangesAsync();

            TempData["Result"] = $"Lokace {location.Code} uložena.";

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// An empty box means "use the convention", which is a legitimate answer and not a
        /// missing one. A code that is filled in has to fit the column and must not be
        /// somebody else's worksheet - pointing Brno's requirements into Prague's queue is
        /// the kind of mistake nobody notices until the parts arrive at the wrong warehouse.
        /// </summary>
        private async Task<(string? Code, string? Error)> ResolveAsync(
            string? typed, Location location, string kind)
        {
            var code = (typed ?? "").Trim();

            if (code.Length == 0)
            {
                return (null, null);
            }

            if (code.Length > 20)
            {
                return (null, $"Kód sešitu '{code}' je delší než 20 znaků.");
            }

            var existing = await _context.RequirementWorksheets
                .AsNoTracking()
                .FirstOrDefaultAsync(w => w.Code == code);

            if (existing != null
                && !string.IsNullOrWhiteSpace(existing.Location_Code)
                && !string.Equals(existing.Location_Code, location.Code, StringComparison.OrdinalIgnoreCase))
            {
                return (null,
                    $"Sešit {code} patří lokaci {existing.Location_Code}, ne {location.Code}.");
            }

            // A code nobody has used yet is fine: the worksheet is created the first time a
            // requirement lands in it, exactly as DILY- has always worked.
            return (code, null);
        }

        private async Task<LocationsViewModel> BuildAsync()
        {
            var locations = await _context.Locations
                .AsNoTracking()
                .OrderBy(l => l.Code)
                .ToListAsync();

            var worksheets = await _context.RequirementWorksheets
                .AsNoTracking()
                .OrderBy(w => w.Code)
                .ToListAsync();

            var lineCounts = await _context.RequirementWorksheetLines
                .AsNoTracking()
                .GroupBy(l => l.Worksheet_Code)
                .Select(g => new { Code = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Code, x => x.Count);

            return new LocationsViewModel
            {
                CanEdit = _currentUser.HasPermission(Permissions.SetupInventoryEdit),
                Rows = locations.Select(l => new LocationRowViewModel
                {
                    Code = l.Code,
                    Description = l.Description,
                    Worksheet_Code_Stock = l.Worksheet_Code_Stock,
                    Worksheet_Code_Urgent = l.Worksheet_Code_Urgent,
                    Effective_Stock = l.WorksheetCodeFor(WorksheetKind.Stock),
                    Effective_Urgent = l.WorksheetCodeFor(WorksheetKind.Urgent),
                    Stock_Exists = worksheets.Any(w =>
                        string.Equals(w.Code, l.WorksheetCodeFor(WorksheetKind.Stock),
                            StringComparison.OrdinalIgnoreCase)),
                    Urgent_Exists = worksheets.Any(w =>
                        string.Equals(w.Code, l.WorksheetCodeFor(WorksheetKind.Urgent),
                            StringComparison.OrdinalIgnoreCase)),
                    // Only this location's worksheets, plus the ones nobody assigned: those
                    // are the codes this location may legitimately be pointed at.
                    Choices = worksheets
                        .Where(w => string.IsNullOrWhiteSpace(w.Location_Code)
                                    || string.Equals(w.Location_Code, l.Code,
                                        StringComparison.OrdinalIgnoreCase))
                        .Select(w => new LocationWorksheetChoice
                        {
                            Code = w.Code,
                            Description = w.Description,
                            Default_Order_Type = w.Default_Order_Type,
                            Line_Count = lineCounts.TryGetValue(w.Code, out var n) ? n : 0
                        })
                        .ToList()
                }).ToList()
            };
        }
    }
}
