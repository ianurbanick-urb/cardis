using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Controllers
{
    /// <summary>
    /// Reads back the audit trail: sign-ins and changes to users, roles and rights, newest
    /// first, with a filter on the user and on what was touched.
    /// </summary>
    [HasPermission(Permissions.SetupSystemView)]
    public class AuditLogController : Controller
    {
        private const int PageSize = 200;

        private readonly CardisDbContext _context;

        public AuditLogController(CardisDbContext context)
        {
            _context = context;
        }

        public async Task<IActionResult> Index(string? user, string? entity)
        {
            var query = _context.AuditLog.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(user))
            {
                query = query.Where(entry => entry.User_Name != null && entry.User_Name.Contains(user));
            }

            if (!string.IsNullOrWhiteSpace(entity))
            {
                query = query.Where(entry => entry.Entity == entity);
            }

            ViewData["user"] = user;
            ViewData["entity"] = entity;
            ViewData["entities"] = await _context.AuditLog
                .AsNoTracking()
                .Select(entry => entry.Entity)
                .Distinct()
                .OrderBy(value => value)
                .ToListAsync();

            var entries = await query
                .OrderByDescending(entry => entry.Entry_No)
                .Take(PageSize)
                .ToListAsync();

            return View(entries);
        }
    }
}
