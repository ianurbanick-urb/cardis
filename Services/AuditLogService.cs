using CARDIS.Data;
using CARDIS.Models;

namespace CARDIS.Services
{
    /// <summary>
    /// Writes the trail the "Log změn" page in Setup shows: sign-ins, and every change to users,
    /// roles and rights. Entries are appended with the surrounding unit of work, so a change that
    /// is rolled back leaves no entry behind.
    /// </summary>
    public class AuditLogService
    {
        public const string EntitySignIn = "Sign-in";
        public const string EntityUser = "User";
        public const string EntityRole = "Role";

        private readonly CardisDbContext _context;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AuditLogService(CardisDbContext context, IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>Queues an entry; it reaches the database with the next SaveChanges.</summary>
        public void Add(string entity, string? key, string action, string? details = null, string? userName = null)
        {
            _context.AuditLog.Add(new AuditLogEntry
            {
                Timestamp = DateTime.Now,
                User_Name = userName ?? _httpContextAccessor.HttpContext?.User?.Identity?.Name ?? "(anonymní)",
                Entity = entity,
                Entity_Key = key,
                Action = action,
                Details = details
            });
        }

        /// <summary>Appends an entry on its own, for places that have nothing else to save.</summary>
        public async Task WriteAsync(string entity, string? key, string action, string? details = null, string? userName = null)
        {
            Add(entity, key, action, details, userName);
            await _context.SaveChangesAsync();
        }
    }
}
