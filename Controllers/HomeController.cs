using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;

namespace CARDIS.Controllers
{
    public class HomeController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentRoleService _currentRoleService;
        private readonly ICurrentUserService _currentUser;
        private readonly HomeFeedService _homeFeedService;

        public HomeController(
            CardisDbContext context,
            ICurrentRoleService currentRoleService,
            ICurrentUserService currentUser,
            HomeFeedService homeFeedService)
        {
            _context = context;
            _currentRoleService = currentRoleService;
            _currentUser = currentUser;
            _homeFeedService = homeFeedService;
        }

        public async Task<IActionResult> Index(DateOnly? date)
        {
            var widgets = await _homeFeedService.GetConfiguredWidgetsAsync();

            // A role with no widgets configured gets the plain welcome page with its menu.
            if (widgets.Count == 0)
            {
                return View("Welcome", await BuildWelcomeAsync());
            }

            var selectedDate = date ?? DateOnly.FromDateTime(DateTime.Today);
            var feed = await _homeFeedService.GetFeedAsync(selectedDate, HomeFeedService.AllCategories);

            return View(feed);
        }

        /// <summary>
        /// The single endpoint the day navigation and the tabs refetch - returns the rendered
        /// feed, so switching a day or a tab does not reload the page.
        /// </summary>
        public async Task<IActionResult> Feed(DateOnly? date, string? category)
        {
            var selectedDate = date ?? DateOnly.FromDateTime(DateTime.Today);
            var feed = await _homeFeedService.GetFeedAsync(selectedDate, category);

            return PartialView("_Feed", feed);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }

        private async Task<WelcomeViewModel> BuildWelcomeAsync()
        {
            var roleCodes = _currentRoleService.GetRoleCodes().ToList();

            var roles = await _context.Roles
                .Where(role => roleCodes.Contains(role.Code))
                .OrderBy(role => role.Code)
                .ToListAsync();

            return new WelcomeViewModel
            {
                RoleNames = roles.Count == 0
                    ? roleCodes
                    : roles.Select(role => role.Description ?? role.Code).ToList(),
                BranchName = _currentUser.BranchCode
            };
        }
    }
}
