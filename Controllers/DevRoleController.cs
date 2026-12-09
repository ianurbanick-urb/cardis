using CARDIS.Data;
using CARDIS.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// The development-only role switch in the top bar. It writes the chosen role into a
    /// cookie; there is no login yet, so this is how a role is "assumed". It disappears once
    /// authentication provides the user's real roles.
    /// </summary>
    public class DevRoleController : Controller
    {
        private readonly CardisDbContext _context;

        public DevRoleController(CardisDbContext context)
        {
            _context = context;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Switch(string roleCode, string? returnUrl)
        {
            var exists = await _context.Roles.AnyAsync(role => role.Code == roleCode);

            if (exists)
            {
                Response.Cookies.Append(CookieCurrentRoleService.CookieName, roleCode, new CookieOptions
                {
                    HttpOnly = false,
                    IsEssential = true,
                    Expires = DateTimeOffset.Now.AddDays(30)
                });
            }
            else
            {
                TempData["PostError"] = $"Role '{roleCode}' neexistuje.";
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToAction("Index", "Home");
        }
    }
}
