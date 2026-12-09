using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using CARDIS.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Signing in, signing out and changing a password. Every attempt - good or bad - ends up in
    /// the audit log, which is the only record of who tried to get in.
    /// </summary>
    public class AccountController : Controller
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly CardisDbContext _context;
        private readonly AuditLogService _audit;
        private readonly PermissionService _permissions;

        public AccountController(
            SignInManager<ApplicationUser> signInManager,
            UserManager<ApplicationUser> userManager,
            CardisDbContext context,
            AuditLogService audit,
            PermissionService permissions)
        {
            _signInManager = signInManager;
            _userManager = userManager;
            _context = context;
            _audit = audit;
            _permissions = permissions;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Home");
            }

            return View(new LoginViewModel { ReturnUrl = returnUrl });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await _userManager.FindByNameAsync(model.UserName);

            // A blocked account is turned away before the password is even checked, but the
            // message stays the same so the form never says which half was wrong.
            if (user is null || !user.Is_Active)
            {
                await _audit.WriteAsync(AuditLogService.EntitySignIn, model.UserName, "Failed",
                    user is null ? "Neznámé přihlašovací jméno." : "Účet je zablokovaný.",
                    model.UserName);
                ModelState.AddModelError(string.Empty, "Nesprávné jméno nebo heslo.");
                return View(model);
            }

            var result = await _signInManager.PasswordSignInAsync(
                user, model.Password, model.RememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                await _audit.WriteAsync(AuditLogService.EntitySignIn, user.UserName, "Success", null, user.UserName);
                _permissions.Invalidate(user.Id);

                if (user.Must_Change_Password)
                {
                    return RedirectToAction(nameof(ChangePassword));
                }

                if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                {
                    return Redirect(model.ReturnUrl);
                }

                return RedirectToAction("Index", "Home");
            }

            if (result.IsLockedOut)
            {
                await _audit.WriteAsync(AuditLogService.EntitySignIn, user.UserName, "Locked out",
                    "Účet byl dočasně zablokován po opakovaných chybných pokusech.", user.UserName);
                ModelState.AddModelError(string.Empty,
                    "Účet je po opakovaných chybných pokusech dočasně zablokovaný. Zkuste to za 15 minut.");
                return View(model);
            }

            await _audit.WriteAsync(AuditLogService.EntitySignIn, user.UserName, "Failed",
                "Nesprávné heslo.", user.UserName);
            ModelState.AddModelError(string.Empty, "Nesprávné jméno nebo heslo.");
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var userName = User.Identity?.Name;
            await _signInManager.SignOutAsync();

            if (!string.IsNullOrEmpty(userName))
            {
                await _audit.WriteAsync(AuditLogService.EntitySignIn, userName, "Sign out", null, userName);
            }

            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public async Task<IActionResult> ChangePassword()
        {
            var user = await _userManager.GetUserAsync(User);

            if (user is null)
            {
                return RedirectToAction(nameof(Login));
            }

            return View(new ChangePasswordViewModel { IsForced = user.Must_Change_Password });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            var user = await _userManager.GetUserAsync(User);

            if (user is null)
            {
                return RedirectToAction(nameof(Login));
            }

            model.IsForced = user.Must_Change_Password;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await _userManager.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, Translate(error));
                }

                return View(model);
            }

            user.Must_Change_Password = false;
            await _userManager.UpdateAsync(user);
            await _signInManager.RefreshSignInAsync(user);
            _permissions.Invalidate(user.Id);

            await _audit.WriteAsync(AuditLogService.EntityUser, user.UserName, "Password changed",
                "Uživatel si změnil heslo.", user.UserName);

            TempData["AccountMessage"] = "Heslo bylo změněno.";
            return RedirectToAction("Index", "Home");
        }

        [AllowAnonymous]
        public IActionResult Denied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View();
        }

        /// <summary>Identity reports its errors in English; the few that users actually see are in Czech.</summary>
        private static string Translate(IdentityError error) => error.Code switch
        {
            "PasswordMismatch" => "Stávající heslo není správné.",
            "PasswordTooShort" => "Heslo musí mít aspoň 8 znaků.",
            "PasswordRequiresDigit" => "Heslo musí obsahovat číslici.",
            "PasswordRequiresLower" => "Heslo musí obsahovat malé písmeno.",
            "PasswordRequiresUpper" => "Heslo musí obsahovat velké písmeno.",
            _ => error.Description
        };
    }
}
