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
    /// The Setup hub: every settings page as a tile, grouped by area. What it offers comes
    /// from Setup_Item, so a new settings page is added with a row, not by editing this view.
    /// </summary>
    [HasPermission(Permissions.SetupView)]
    public class SetupController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public SetupController(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IActionResult> Index()
        {
            var all = await _context.SetupItems
                .AsNoTracking()
                .OrderBy(item => item.Sort_Order)
                .ThenBy(item => item.Code)
                .ToListAsync();

            // A tile the user cannot open would only lead to the 403 page.
            var items = all
                .Where(item => string.IsNullOrWhiteSpace(item.Required_Permission)
                    || _currentUser.HasPermission(item.Required_Permission))
                .ToList();

            var vm = new SetupHubViewModel
            {
                Areas = items
                    .GroupBy(item => item.Area ?? "")
                    .OrderBy(group => SetupItem.AreaOrder(group.Key))
                    .ThenBy(group => group.Key)
                    .Select(group => new SetupAreaViewModel
                    {
                        Area = group.Key,
                        Tiles = group
                            .OrderBy(item => item.Sort_Order)
                            .Select(item => new SetupTileViewModel
                            {
                                Code = item.Code,
                                Title = item.Title ?? item.Code,
                                Description = item.Description,
                                Controller = item.Controller ?? "Setup",
                                Action = item.Action ?? "Index"
                            })
                            .ToList()
                    })
                    .ToList()
            };

            return View(vm);
        }
    }
}
