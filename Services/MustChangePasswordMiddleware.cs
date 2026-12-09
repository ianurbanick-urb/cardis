using System.Security.Claims;
using CARDIS.Data;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// After a password reset the user may do one thing: change the password. Every other page
    /// sends them back to Account/ChangePassword until the flag is cleared.
    /// </summary>
    public class MustChangePasswordMiddleware
    {
        private static readonly string[] AllowedPaths =
        {
            "/Account/ChangePassword",
            "/Account/Logout",
            "/Account/Login",
            "/Account/Denied"
        };

        private readonly RequestDelegate _next;

        public MustChangePasswordMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context, CardisDbContext db)
        {
            var userId = context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
            var path = context.Request.Path.Value ?? "";

            var isAllowed = AllowedPaths.Any(allowed => path.StartsWith(allowed, StringComparison.OrdinalIgnoreCase))
                || path.StartsWith("/css/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/js/", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase);

            if (!string.IsNullOrEmpty(userId) && !isAllowed)
            {
                var mustChange = await db.Users
                    .Where(u => u.Id == userId)
                    .Select(u => u.Must_Change_Password)
                    .FirstOrDefaultAsync();

                if (mustChange)
                {
                    context.Response.Redirect("/Account/ChangePassword");
                    return;
                }
            }

            await _next(context);
        }
    }

    public static class MustChangePasswordMiddlewareExtensions
    {
        public static IApplicationBuilder UseMustChangePassword(this IApplicationBuilder app) =>
            app.UseMiddleware<MustChangePasswordMiddleware>();
    }
}
