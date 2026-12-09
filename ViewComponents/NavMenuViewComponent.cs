using CARDIS.Data;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.ViewComponents
{
    /// <summary>
    /// Builds the left menu from Role_Menu_Item for the current user's roles - the union over
    /// every role held - grouped by Menu_Item.Group_Name and ordered by Sort_Order.
    /// </summary>
    public class NavMenuViewComponent : ViewComponent
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentRoleService _currentRoleService;

        public NavMenuViewComponent(CardisDbContext context, ICurrentRoleService currentRoleService)
        {
            _context = context;
            _currentRoleService = currentRoleService;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var roleCodes = _currentRoleService.GetRoleCodes().ToList();

            var items = await (
                from assignment in _context.RoleMenuItems
                join item in _context.MenuItems on assignment.Menu_Item_Code equals item.Code
                where roleCodes.Contains(assignment.Role_Code) && !item.Hidden
                orderby item.Sort_Order, item.Code
                select new
                {
                    item.Code,
                    item.Group_Name,
                    item.Title,
                    item.Controller,
                    item.Action,
                    item.Route_Values,
                    item.Icon,
                    item.Sort_Order
                })
                .Distinct()
                .ToListAsync();

            var currentController = (string?)RouteData.Values["controller"];
            var currentAction = (string?)RouteData.Values["action"];
            var currentDocumentType = Request.Query["documentType"].ToString();

            var groups = items
                .GroupBy(item => item.Group_Name ?? "")
                .OrderBy(group => group.Min(item => item.Sort_Order))
                .Select(group => new NavMenuGroupViewModel
                {
                    GroupName = group.Key,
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
