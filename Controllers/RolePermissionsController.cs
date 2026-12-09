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
    /// "Role a práva": what each role is allowed to do, as one matrix. It replaces the older
    /// "Role a menu" page - the menu now follows the rights rather than its own table.
    /// </summary>
    [HasPermission(Permissions.SetupRolesEdit)]
    public class RolePermissionsController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly PermissionService _permissions;
        private readonly AuditLogService _audit;

        public RolePermissionsController(
            CardisDbContext context,
            PermissionService permissions,
            AuditLogService audit)
        {
            _context = context;
            _permissions = permissions;
            _audit = audit;
        }

        public async Task<IActionResult> Index()
        {
            return View(await BuildMatrixAsync());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(string[] assignments)
        {
            // Each checked box posts "ROLE|Permission.Code"; everything else is unchecked.
            var wanted = new HashSet<(string Role, string Permission)>();

            foreach (var assignment in assignments ?? Array.Empty<string>())
            {
                var parts = assignment.Split('|', 2);

                if (parts.Length == 2)
                {
                    wanted.Add((parts[0], parts[1]));
                }
            }

            var existing = await _context.RolePermissions.ToListAsync();
            var existingKeys = existing
                .Select(r => (r.Role_Code, r.Permission_Code))
                .ToHashSet();

            var added = wanted.Where(key => !existingKeys.Contains(key)).ToList();
            var removed = existing
                .Where(r => !wanted.Contains((r.Role_Code, r.Permission_Code)))
                .ToList();

            foreach (var key in added)
            {
                _context.RolePermissions.Add(new RolePermission
                {
                    Role_Code = key.Role,
                    Permission_Code = key.Permission
                });
            }

            _context.RolePermissions.RemoveRange(removed);

            if (added.Count > 0 || removed.Count > 0)
            {
                _audit.Add(AuditLogService.EntityRole, null, "Permissions changed",
                    $"Přidáno: {Describe(added.Select(a => $"{a.Role}:{a.Permission}"))}; " +
                    $"odebráno: {Describe(removed.Select(r => $"{r.Role_Code}:{r.Permission_Code}"))}");
            }

            await _context.SaveChangesAsync();

            // Anybody holding one of these roles has different rights from now on.
            _permissions.InvalidateAll();

            TempData["SetupMessage"] = added.Count == 0 && removed.Count == 0
                ? "Beze změny."
                : $"Uloženo: přidáno {added.Count}, odebráno {removed.Count} práv.";

            return RedirectToAction(nameof(Index));
        }

        private static string Describe(IEnumerable<string> keys)
        {
            var list = keys.ToList();

            if (list.Count == 0)
            {
                return "nic";
            }

            // The whole list would be unreadable when a role is granted everything at once.
            return list.Count <= 10
                ? string.Join(", ", list)
                : string.Join(", ", list.Take(10)) + $" a dalších {list.Count - 10}";
        }

        private async Task<RolePermissionMatrixViewModel> BuildMatrixAsync()
        {
            var roles = await _context.Roles
                .AsNoTracking()
                .OrderBy(role => role.Code)
                .Select(role => new RoleColumnViewModel
                {
                    Code = role.Code,
                    Title = role.Description ?? role.Code
                })
                .ToListAsync();

            var permissions = await _context.Permissions
                .AsNoTracking()
                .OrderBy(permission => permission.Sort_Order)
                .ThenBy(permission => permission.Code)
                .ToListAsync();

            var assignments = await _context.RolePermissions
                .AsNoTracking()
                .ToListAsync();

            var byPermission = assignments
                .GroupBy(a => a.Permission_Code)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(a => a.Role_Code).ToHashSet(StringComparer.OrdinalIgnoreCase),
                    StringComparer.OrdinalIgnoreCase);

            return new RolePermissionMatrixViewModel
            {
                Roles = roles,
                Areas = permissions
                    .GroupBy(permission => permission.Area ?? "")
                    .Select(group => new PermissionAreaViewModel
                    {
                        Area = group.Key,
                        Permissions = group
                            .Select(permission => new PermissionRowViewModel
                            {
                                Code = permission.Code,
                                Description = permission.Description,
                                RoleCodes = byPermission.TryGetValue(permission.Code, out var holders)
                                    ? holders
                                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                            })
                            .ToList()
                    })
                    .ToList()
            };
        }
    }
}
