using CARDIS.Data;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.ViewComponents
{
    /// <summary>
    /// Builds the left menu from Menu_Item: an item is drawn when the signed-in user has its
    /// Required_Permission, grouped by Group_Name and ordered by Sort_Order. An item without a
    /// required permission is open to everyone who is signed in.
    /// </summary>
    public class NavMenuViewComponent : ViewComponent
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public NavMenuViewComponent(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            if (!_currentUser.IsSignedIn)
            {
                return View(new List<NavMenuGroupViewModel>());
            }

            var all = await _context.MenuItems
                .AsNoTracking()
                .Where(item => !item.Hidden)
                .OrderBy(item => item.Sort_Order)
                .ThenBy(item => item.Code)
                .Select(item => new
                {
                    item.Code,
                    item.Group_Name,
                    item.Title,
                    item.Controller,
                    item.Action,
                    item.Route_Values,
                    item.Icon,
                    item.Sort_Order,
                    item.Required_Permission
                })
                .ToListAsync();

            var items = all
                .Where(item => string.IsNullOrWhiteSpace(item.Required_Permission)
                    || _currentUser.HasPermission(item.Required_Permission))
                .ToList();

            var currentController = (string?)RouteData.Values["controller"];
            var currentAction = (string?)RouteData.Values["action"];
            var currentDocumentType = Request.Query["documentType"].ToString();

            var groups = items
                .GroupBy(item => item.Group_Name ?? "")
                .OrderBy(group => group.Min(item => item.Sort_Order))
                .Select(group => new NavMenuGroupViewModel
                {
                    GroupName = group.Key,
                    Icon = GroupIcon(group.Key, group.OrderBy(item => item.Sort_Order).First().Icon),
                    Items = group
                        .OrderBy(item => item.Sort_Order)
                        .Select(item =>
                        {
                            var routeValues = ParseRouteValues(item.Route_Values);

                            routeValues.TryGetValue("documentType", out var itemDocumentType);

                            var isActive =
                                string.Equals(item.Controller, currentController, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(item.Action, currentAction, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(itemDocumentType ?? "", currentDocumentType, StringComparison.OrdinalIgnoreCase);

                            return new NavMenuItemViewModel
                            {
                                Code = item.Code,
                                Title = item.Title ?? item.Code,
                                Controller = item.Controller ?? "Home",
                                Action = item.Action ?? "Index",
                                RouteValues = routeValues,
                                Icon = string.IsNullOrWhiteSpace(item.Icon) ? "bi-circle" : item.Icon,
                                IsActive = isActive
                            };
                        })
                        .ToList()
                })
                .ToList();

            return View(groups);
        }

        /// <summary>
        /// What the rail draws for a whole group. Menu_Item carries an icon per item only, so
        /// the group's own mark is read from its name; anything unmapped keeps the first
        /// item's icon, which is at least about the right part of the application.
        /// </summary>
        private static string GroupIcon(string groupName, string? firstItemIcon) => groupName switch
        {
            "Sklad" => "bi-boxes",
            "Prodej" => "bi-cart3",
            "Nákup" => "bi-bag",
            "Vozidla" => "bi-car-front",
            "Kartotéky" => "bi-folder2-open",
            "Servis" => "bi-tools",
            _ => string.IsNullOrWhiteSpace(firstItemIcon) ? "bi-circle" : firstItemIcon!
        };

        /// <summary>"documentType=Order&amp;foo=bar" as route data.</summary>
        private static Dictionary<string, string> ParseRouteValues(string? routeValues)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (string.IsNullOrWhiteSpace(routeValues))
            {
                return result;
            }

            foreach (var pair in routeValues.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Split('=', 2);

                if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]))
                {
                    result[parts[0].Trim()] = parts[1].Trim();
                }
            }

            return result;
        }
    }
}
