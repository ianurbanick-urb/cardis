using CARDIS.Authorization;
using CARDIS.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Which number series each document kind uses - per branch and location, because the
    /// number a document gets says where it was made. One location is shown at a time; the
    /// page opens on the user's own.
    /// </summary>
    [HasPermission(Permissions.SetupGeneralView)]
    public class NoSeriesSetupController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public NoSeriesSetupController(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index(string? branch = null, string? location = null)
        {
            var places = await _context.Locations
                .AsNoTracking()
                .Join(_context.Branches, l => l.BranchID, b => b.BranchID,
                    (l, b) => new NoSeriesPlaceViewModel { BranchCode = b.Code ?? "", LocationCode = l.Code })
                .Where(place => place.BranchCode != "")
                .OrderBy(place => place.BranchCode)
                .ThenBy(place => place.LocationCode)
                .ToListAsync();

            var selected = places.FirstOrDefault(place =>
                    place.BranchCode == branch && place.LocationCode == location)
                ?? places.FirstOrDefault(place =>
                    place.BranchCode == _currentUser.BranchCode
                    && place.LocationCode == _currentUser.GetDefaultLocationCode())
                ?? places.FirstOrDefault();

            var assignments = selected is null
                ? new Dictionary<string, string?>()
                : await _context.BranchNoSeriesSetups
                    .AsNoTracking()
                    .Where(setup => setup.Branch_ID == selected.BranchCode
                        && setup.Location_Code == selected.LocationCode)
                    .ToDictionaryAsync(setup => setup.Register_Code, setup => setup.No_Series_Code);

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

            ViewBag.Places = places;
            ViewBag.SelectedBranch = selected?.BranchCode;
            ViewBag.SelectedLocation = selected?.LocationCode;

            await PopulateNoSeriesListAsync();

            return View(sections);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(Permissions.SetupGeneralEdit)]
        public async Task<IActionResult> Update(string branch, string location, string registerCode, string? noSeriesCode)
        {
            var row = await _context.BranchNoSeriesSetups
                .FirstOrDefaultAsync(s => s.Branch_ID == branch
                    && s.Location_Code == location
                    && s.Register_Code == registerCode);

            if (row == null)
            {
                row = new BranchNoSeriesSetup
                {
                    Branch_ID = branch,
                    Location_Code = location,
                    Register_Code = registerCode
                };
                _context.BranchNoSeriesSetups.Add(row);
            }

            row.No_Series_Code = string.IsNullOrWhiteSpace(noSeriesCode) ? null : noSeriesCode;

            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index), new { branch, location });
        }

        private async Task PopulateNoSeriesListAsync()
        {
            ViewBag.NoSeriesList = await _context.NumberSeries
                .OrderBy(s => s.Code)
                .ToListAsync();
        }
    }
}
