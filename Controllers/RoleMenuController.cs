using CARDIS.Data;
using CARDIS.Models;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Setup page "Role a menu": the matrix of menu items against roles. Same shape as the
    /// No. Series setup grid - server-rendered table, POST, redirect back.
    /// </summary>
    public class RoleMenuController : Controller
    {
        private readonly CardisDbContext _context;

        public RoleMenuController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index()
        {
            var roles = await _context.Roles
                .OrderBy(role => role.Code)
                .Select(role => new RoleColumnViewModel { Code = role.Code, Description = role.Description })
                .ToListAsync();

            var items = await _context.MenuItems
                .OrderBy(item => item.Sort_Order)
                .ThenBy(item => item.Code)
                .ToListAsync();

            var assignments = await _context.RoleMenuItems.ToListAsync();

            var vm = new RoleMenuMatrixViewModel
            {
                Roles = roles,
                Groups = items
                    .GroupBy(item => item.Group_Name ?? "")
                    .OrderBy(group => group.Min(item => item.Sort_Order))
                    .Select(group => new RoleMenuGroupViewModel
                    {
                        GroupName = group.Key,
                        Rows = group
                            .OrderBy(item => item.Sort_Order)
                            .Select(item => new RoleMenuRowViewModel
                            {
                                Code = item.Code,
                                Title = item.Title ?? item.Code,
                                Controller = item.Controller,
                                Action = item.Action,
                                Hidden = item.Hidden,
                                AssignedRoles = assignments
                                    .Where(a => a.Menu_Item_Code == item.Code)
                                    .Select(a => a.Role_Code)
                                    .ToHashSet()
                            })
                            .ToList()
                    })
                    .ToList()
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(string[] assignment)
        {
            // One checkbox per cell, value "ROLE|MENU_ITEM"; what arrives is the whole desired
            // state of the matrix, so the table is reconciled against it in one go.
            var desired = new HashSet<(string RoleCode, string MenuItemCode)>();

            foreach (var value in assignment ?? Array.Empty<string>())
            {
                var parts = value.Split('|', 2);

                if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
                {
                    desired.Add((parts[0], parts[1]));
                }
            }

            var roleCodes = await _context.Roles.Select(role => role.Code).ToListAsync();
            var itemCodes = await _context.MenuItems.Select(item => item.Code).ToListAsync();

            desired.RemoveWhere(pair => !roleCodes.Contains(pair.RoleCode) || !itemCodes.Contains(pair.MenuItemCode));

            var existing = await _context.RoleMenuItems.ToListAsync();

            foreach (var row in existing)
            {
                if (!desired.Contains((row.Role_Code, row.Menu_Item_Code)))
                {
                    _context.RoleMenuItems.Remove(row);
                }
            }

            foreach (var (roleCode, menuItemCode) in desired)
            {
                if (!existing.Any(row => row.Role_Code == roleCode && row.Menu_Item_Code == menuItemCode))
                {
                    _context.RoleMenuItems.Add(new RoleMenuItem
                    {
                        Role_Code = roleCode,
                        Menu_Item_Code = menuItemCode
                    });
                }
            }

            await _context.SaveChangesAsync();

            TempData["PostSuccess"] = "Přiřazení menu k rolím bylo uloženo.";

            return RedirectToAction(nameof(Index));
        }
    }
}
