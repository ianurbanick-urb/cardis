using System.Security.Cryptography;
using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Managing the people who sign in: their roles, the locations they may work with, their
    /// per-user exceptions to what the roles allow, and the two password operations an
    /// administrator needs - a reset and a block.
    ///
    /// Passwords are never typed here. A new account and a reset both get a generated temporary
    /// password that is shown once and has to be changed at the next sign-in.
    /// </summary>
    [HasPermission(Permissions.SetupUsersEdit)]
    public class UsersController : Controller
    {
        private readonly CardisDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly PermissionService _permissions;
        private readonly AuditLogService _audit;

        public UsersController(
            CardisDbContext context,
            UserManager<ApplicationUser> userManager,
            PermissionService permissions,
            AuditLogService audit)
        {
            _context = context;
            _userManager = userManager;
            _permissions = permissions;
            _audit = audit;
        }

        public async Task<IActionResult> Index()
        {
            // The roles and locations of every user in two queries, not one per row.
            var users = await _context.Users
                .AsNoTracking()
                .OrderBy(user => user.UserName)
                .Select(user => new UserListItemViewModel
                {
                    Id = user.Id,
                    UserName = user.UserName ?? "",
                    FullName = user.Full_Name,
                    Email = user.Email,
                    IsActive = user.Is_Active,
                    MustChangePassword = user.Must_Change_Password,
                    IsLockedOut = user.LockoutEnd != null && user.LockoutEnd > DateTimeOffset.Now
                })
                .ToListAsync();

            var ids = users.Select(user => user.Id).ToList();

            var roles = await _context.UserRoles.AsNoTracking()
                .Where(role => ids.Contains(role.User_Id))
                .ToListAsync();

            var locations = await _context.UserLocations.AsNoTracking()
                .Where(location => ids.Contains(location.User_Id))
                .OrderByDescending(location => location.Is_Default)
                .ThenBy(location => location.Location_Code)
                .ToListAsync();

            foreach (var user in users)
            {
                user.RoleCodes = roles.Where(r => r.User_Id == user.Id).Select(r => r.Role_Code).ToList();
                user.LocationCodes = locations
                    .Where(l => l.User_Id == user.Id)
                    .Select(l => l.Is_Default ? l.Location_Code + " *" : l.Location_Code)
                    .ToList();
            }

            return View(users);
        }

        [HttpGet]
        public async Task<IActionResult> Card(string? id)
        {
            UserCardViewModel vm;

            if (string.IsNullOrEmpty(id))
            {
                vm = new UserCardViewModel();
            }
            else
            {
                var user = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);

                if (user is null)
                {
                    return NotFound();
                }

                var exceptions = await _context.UserPermissions.AsNoTracking()
                    .Where(permission => permission.User_Id == id)
                    .ToListAsync();

                vm = new UserCardViewModel
                {
                    Id = user.Id,
                    UserName = user.UserName ?? "",
                    FullName = user.Full_Name,
                    Email = user.Email,
                    IsActive = user.Is_Active,
                    BranchId = user.Branch_ID,
                    SalespersonCode = user.Salesperson_Code,
                    MustChangePassword = user.Must_Change_Password,
                    IsLockedOut = user.LockoutEnd is not null && user.LockoutEnd > DateTimeOffset.Now,
                    SelectedRoles = await _context.UserRoles.AsNoTracking()
                        .Where(role => role.User_Id == id)
                        .Select(role => role.Role_Code)
                        .ToListAsync(),
                    SelectedLocations = await _context.UserLocations.AsNoTracking()
                        .Where(location => location.User_Id == id)
                        .Select(location => location.Location_Code)
                        .ToListAsync(),
                    DefaultLocationCode = await _context.UserLocations.AsNoTracking()
                        .Where(location => location.User_Id == id && location.Is_Default)
                        .Select(location => location.Location_Code)
                        .FirstOrDefaultAsync(),
                    GrantedPermissions = exceptions.Where(e => e.Is_Granted).Select(e => e.Permission_Code).ToList(),
                    DeniedPermissions = exceptions.Where(e => !e.Is_Granted).Select(e => e.Permission_Code).ToList()
                };
            }

            await FillLookupsAsync(vm);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Card(UserCardViewModel vm)
        {
            vm.SelectedRoles ??= new List<string>();
            vm.SelectedLocations ??= new List<string>();

            await ValidateAsync(vm);

            if (!ModelState.IsValid)
            {
                await FillLookupsAsync(vm);
                return View(vm);
            }

            ApplicationUser user;
            string? temporaryPassword = null;
            var isNew = string.IsNullOrEmpty(vm.Id);

            if (isNew)
            {
                user = new ApplicationUser
                {
                    UserName = vm.UserName.Trim(),
                    LockoutEnabled = true,
                    EmailConfirmed = true,
                    // A new account always starts with a generated password that has to be
                    // changed - nobody types a password into this form.
                    Must_Change_Password = true
                };

                temporaryPassword = GeneratePassword();
                ApplyEdits(user, vm);

                var created = await _userManager.CreateAsync(user, temporaryPassword);

                if (!created.Succeeded)
                {
                    foreach (var error in created.Errors)
                    {
                        ModelState.AddModelError(string.Empty, error.Description);
                    }

                    await FillLookupsAsync(vm);
                    return View(vm);
                }
            }
            else
            {
                var existing = await _context.Users.FirstOrDefaultAsync(u => u.Id == vm.Id);

                if (existing is null)
                {
                    return NotFound();
                }

                user = existing;
                user.UserName = vm.UserName.Trim();
                user.NormalizedUserName = _userManager.NormalizeName(vm.UserName.Trim());
                ApplyEdits(user, vm);
            }

            await SaveRolesAsync(user.Id, vm.SelectedRoles);
            await SaveLocationsAsync(user.Id, vm.SelectedLocations, vm.DefaultLocationCode);
            await SaveExceptionsAsync(user.Id, vm.GrantedPermissions ?? new(), vm.DeniedPermissions ?? new());

            _audit.Add(AuditLogService.EntityUser, user.UserName, isNew ? "Created" : "Updated",
                $"Role: {string.Join(", ", vm.SelectedRoles)}; lokace: {string.Join(", ", vm.SelectedLocations)} " +
                $"(výchozí {vm.DefaultLocationCode}); aktivní: {(vm.IsActive ? "ano" : "ne")}");

            await _context.SaveChangesAsync();
            _permissions.Invalidate(user.Id);

            TempData["SetupMessage"] = temporaryPassword is null
                ? $"Uživatel {user.UserName} uložen."
                : $"Uživatel {user.UserName} založen. Dočasné heslo: {temporaryPassword} - předejte ho uživateli, " +
                  "při prvním přihlášení si nastaví vlastní.";

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(string id)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);

            if (user is null)
            {
                return NotFound();
            }

            var password = GeneratePassword();
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, password);

            if (!result.Succeeded)
            {
                TempData["SetupMessage"] = "Heslo se nepodařilo resetovat: " +
                    string.Join("; ", result.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Card), new { id });
            }

            user.Must_Change_Password = true;
            await _userManager.UpdateAsync(user);

            await _audit.WriteAsync(AuditLogService.EntityUser, user.UserName, "Password reset",
                "Vygenerováno dočasné heslo, uživatel si ho musí změnit.");

            TempData["SetupMessage"] =
                $"Dočasné heslo pro {user.UserName}: {password} - předejte ho uživateli, při přihlášení si nastaví vlastní.";

            return RedirectToAction(nameof(Card), new { id });
        }

        /// <summary>
        /// Clears the temporary lock that too many wrong passwords caused. It is not the same
        /// as blocking: the account stays active, it is only unlocked again.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unlock(string id)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);

            if (user is null)
            {
                return NotFound();
            }

            user.LockoutEnd = null;
            user.AccessFailedCount = 0;

            _audit.Add(AuditLogService.EntityUser, user.UserName, "Unlocked",
                "Zrušeno dočasné uzamčení po chybných pokusech.");
            await _context.SaveChangesAsync();

            TempData["SetupMessage"] = $"Uživatel {user.UserName} odemčen.";
            return RedirectToAction(nameof(Card), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleBlock(string id)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Id == id);

            if (user is null)
            {
                return NotFound();
            }

            user.Is_Active = !user.Is_Active;

            // Unblocking also clears a lockout from mistyped passwords.
            if (user.Is_Active)
            {
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
            }

            _audit.Add(AuditLogService.EntityUser, user.UserName, user.Is_Active ? "Unblocked" : "Blocked");
            await _context.SaveChangesAsync();
            _permissions.Invalidate(user.Id);

            TempData["SetupMessage"] = user.Is_Active
                ? $"Uživatel {user.UserName} odblokován."
                : $"Uživatel {user.UserName} zablokován.";

            return RedirectToAction(nameof(Card), new { id });
        }

        private static void ApplyEdits(ApplicationUser user, UserCardViewModel vm)
        {
            user.Full_Name = vm.FullName;
            user.Email = vm.Email;
            user.NormalizedEmail = vm.Email?.ToUpperInvariant();
            user.Branch_ID = vm.BranchId;
            user.Salesperson_Code = vm.SalespersonCode;
            user.Is_Active = vm.IsActive;
        }

        /// <summary>
        /// An active user has to be able to work somewhere: at least one location and exactly
        /// one default. When the user belongs to a branch, only that branch's locations count.
        /// </summary>
        private async Task ValidateAsync(UserCardViewModel vm)
        {
            var name = vm.UserName?.Trim() ?? "";

            if (name.Length > 0)
            {
                var normalized = _userManager.NormalizeName(name);
                var taken = await _context.Users
                    .AnyAsync(u => u.NormalizedUserName == normalized && u.Id != vm.Id);

                if (taken)
                {
                    ModelState.AddModelError(nameof(vm.UserName), "Toto přihlašovací jméno už existuje.");
                }
            }

            if (vm.SelectedLocations.Count == 0)
            {
                if (vm.IsActive)
                {
                    ModelState.AddModelError(nameof(vm.SelectedLocations),
                        "Aktivní uživatel musí mít aspoň jednu lokaci.");
                }
            }
            else if (string.IsNullOrEmpty(vm.DefaultLocationCode) || !vm.SelectedLocations.Contains(vm.DefaultLocationCode))
            {
                ModelState.AddModelError(nameof(vm.DefaultLocationCode),
                    "Vyberte právě jednu výchozí lokaci z přiřazených.");
            }

            if (vm.BranchId is not null && vm.SelectedLocations.Count > 0)
            {
                var allowed = await _context.Locations
                    .Where(location => location.BranchID == vm.BranchId)
                    .Select(location => location.Code)
                    .ToListAsync();

                var outside = vm.SelectedLocations.Except(allowed, StringComparer.OrdinalIgnoreCase).ToList();

                if (outside.Count > 0)
                {
                    ModelState.AddModelError(nameof(vm.SelectedLocations),
                        $"Lokace mimo pobočku uživatele: {string.Join(", ", outside)}.");
                }
            }
        }

        private async Task SaveRolesAsync(string userId, List<string> roleCodes)
        {
            var existing = await _context.UserRoles.Where(role => role.User_Id == userId).ToListAsync();

            _context.UserRoles.RemoveRange(
                existing.Where(role => !roleCodes.Contains(role.Role_Code)));

            foreach (var code in roleCodes.Where(code => existing.All(role => role.Role_Code != code)))
            {
                _context.UserRoles.Add(new UserRole { User_Id = userId, Role_Code = code });
            }
        }

        private async Task SaveLocationsAsync(string userId, List<string> locationCodes, string? defaultCode)
        {
            var existing = await _context.UserLocations.Where(location => location.User_Id == userId).ToListAsync();

            _context.UserLocations.RemoveRange(
                existing.Where(location => !locationCodes.Contains(location.Location_Code)));

            foreach (var code in locationCodes)
            {
                var row = existing.FirstOrDefault(location => location.Location_Code == code);

                if (row is null)
                {
                    _context.UserLocations.Add(new UserLocation
                    {
                        User_Id = userId,
                        Location_Code = code,
                        Is_Default = code == defaultCode
                    });
                }
                else
                {
                    row.Is_Default = code == defaultCode;
                }
            }
        }

        private async Task SaveExceptionsAsync(string userId, List<string> granted, List<string> denied)
        {
            var existing = await _context.UserPermissions.Where(p => p.User_Id == userId).ToListAsync();
            var wanted = granted.Select(code => (Code: code, Granted: true))
                .Concat(denied.Select(code => (Code: code, Granted: false)))
                .ToList();

            _context.UserPermissions.RemoveRange(
                existing.Where(p => wanted.All(w => w.Code != p.Permission_Code)));

            foreach (var (code, isGranted) in wanted)
            {
                var row = existing.FirstOrDefault(p => p.Permission_Code == code);

                if (row is null)
                {
                    _context.UserPermissions.Add(new UserPermission
                    {
                        User_Id = userId,
                        Permission_Code = code,
                        Is_Granted = isGranted
                    });
                }
                else
                {
                    row.Is_Granted = isGranted;
                }
            }
        }

        private async Task FillLookupsAsync(UserCardViewModel vm)
        {
            vm.AllRoles = await _context.Roles
                .AsNoTracking()
                .OrderBy(role => role.Code)
                .Select(role => new RoleChoiceViewModel { Code = role.Code, Title = role.Description ?? role.Code })
                .ToListAsync();

            vm.AllLocations = await _context.Locations
                .AsNoTracking()
                .OrderBy(location => location.Code)
                .Select(location => new LocationChoiceViewModel
                {
                    Code = location.Code,
                    Description = location.Description,
                    BranchId = location.BranchID
                })
                .ToListAsync();

            vm.AllBranches = await _context.Branches
                .AsNoTracking()
                .OrderBy(branch => branch.Description)
                .Select(branch => new BranchChoiceViewModel
                {
                    Id = branch.BranchID,
                    Title = branch.Description ?? branch.BranchID.ToString()
                })
                .ToListAsync();

            var fromRoles = vm.SelectedRoles.Count == 0
                ? new List<string>()
                : await _context.RolePermissions
                    .AsNoTracking()
                    .Where(r => vm.SelectedRoles.Contains(r.Role_Code))
                    .Select(r => r.Permission_Code)
                    .Distinct()
                    .ToListAsync();

            vm.AllPermissions = await _context.Permissions
                .AsNoTracking()
                .OrderBy(permission => permission.Sort_Order)
                .Select(permission => new PermissionChoiceViewModel
                {
                    Code = permission.Code,
                    Area = permission.Area,
                    Description = permission.Description
                })
                .ToListAsync();

            foreach (var permission in vm.AllPermissions)
            {
                permission.FromRole = fromRoles.Contains(permission.Code);
            }
        }

        /// <summary>
        /// A temporary password that satisfies the password rules. It is shown to the
        /// administrator once and stored only as the hash Identity makes of it.
        /// </summary>
        private static string GeneratePassword()
        {
            const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
            const string lower = "abcdefghijkmnpqrstuvwxyz";
            const string digits = "23456789";
            var alphabet = upper + lower + digits;

            var characters = new List<char>
            {
                upper[RandomNumberGenerator.GetInt32(upper.Length)],
                lower[RandomNumberGenerator.GetInt32(lower.Length)],
                digits[RandomNumberGenerator.GetInt32(digits.Length)]
            };

            while (characters.Count < 12)
            {
                characters.Add(alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]);
            }

            // Shuffle so the guaranteed characters are not always in the same place.
            for (var i = characters.Count - 1; i > 0; i--)
            {
                var j = RandomNumberGenerator.GetInt32(i + 1);
                (characters[i], characters[j]) = (characters[j], characters[i]);
            }

            return new string(characters.ToArray());
        }
    }
}
