using CARDIS.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CARDIS.Services
{
    /// <summary>
    /// Everything the application needs to know about what a signed-in user may do. Built once
    /// per user and then cached, so the menu, the buttons and the authorization handler all read
    /// the same answer without going back to the database on every check.
    /// </summary>
    public sealed class UserAccess
    {
        public string UserId { get; init; } = "";
        public string UserName { get; init; } = "";
        public string DisplayName { get; init; } = "";
        public Guid? BranchId { get; init; }

        /// <summary>The branch code (e.g. PRAHA) that goes on every document the user makes.</summary>
        public string? BranchCode { get; init; }
        public bool IsActive { get; init; }
        public IReadOnlyList<string> RoleCodes { get; init; } = Array.Empty<string>();
        public IReadOnlySet<string> Permissions { get; init; } = new HashSet<string>();
        public IReadOnlyList<string> LocationCodes { get; init; } = Array.Empty<string>();
        public string? DefaultLocationCode { get; init; }

        public bool HasPermission(string code) => Permissions.Contains(code);

        public static readonly UserAccess None = new();
    }

    /// <summary>
    /// Works out the effective rights of a user: the union of what their roles grant, plus their
    /// own granted exceptions, minus their own denied ones - a deny always wins.
    ///
    /// The answer is cached per user. Anything that changes rights (the role matrix, a user's
    /// roles or exceptions) calls Invalidate, so a change shows up without waiting for the
    /// cache to expire - and certainly by the next sign-in.
    /// </summary>
    public class PermissionService
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(20);

        private readonly IMemoryCache _cache;
        private readonly IServiceScopeFactory _scopeFactory;

        /// <summary>
        /// Bumped when rights change for everyone (the role matrix). It is part of the cache key,
        /// so one increment retires every cached user at once.
        /// </summary>
        private static int _generation;

        public PermissionService(IMemoryCache cache, IServiceScopeFactory scopeFactory)
        {
            _cache = cache;
            _scopeFactory = scopeFactory;
        }

        private static string CacheKey(string userId) => $"user-access:{Volatile.Read(ref _generation)}:{userId}";

        public UserAccess GetAccess(string? userId)
        {
            if (string.IsNullOrEmpty(userId))
            {
                return UserAccess.None;
            }

            if (_cache.TryGetValue(CacheKey(userId), out UserAccess? cached) && cached is not null)
            {
                return cached;
            }

            var access = Load(userId);
            _cache.Set(CacheKey(userId), access, CacheDuration);
            return access;
        }

        /// <summary>One user's rights changed - their roles, their exceptions, their locations.</summary>
        public void Invalidate(string userId) => _cache.Remove(CacheKey(userId));

        /// <summary>A role's rights changed, which can affect anybody holding it.</summary>
        public void InvalidateAll() => Interlocked.Increment(ref _generation);

        private UserAccess Load(string userId)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CardisDbContext>();

            var user = db.Users.AsNoTracking().FirstOrDefault(u => u.Id == userId);

            if (user is null)
            {
                return UserAccess.None;
            }

            var roleCodes = db.UserRoles.AsNoTracking()
                .Where(r => r.User_Id == userId)
                .Select(r => r.Role_Code)
                .ToList();

            // One round trip per source, then the sets are combined in memory - the exception
            // table is tiny and the role join is a single IN (...).
            var fromRoles = db.RolePermissions.AsNoTracking()
                .Where(r => roleCodes.Contains(r.Role_Code))
                .Select(r => r.Permission_Code)
                .Distinct()
                .ToList();

            var exceptions = db.UserPermissions.AsNoTracking()
                .Where(p => p.User_Id == userId)
                .Select(p => new { p.Permission_Code, p.Is_Granted })
                .ToList();

            var permissions = new HashSet<string>(fromRoles, StringComparer.OrdinalIgnoreCase);

            foreach (var exception in exceptions.Where(e => e.Is_Granted))
            {
                permissions.Add(exception.Permission_Code);
            }

            foreach (var exception in exceptions.Where(e => !e.Is_Granted))
            {
                permissions.Remove(exception.Permission_Code);
            }

            var locations = db.UserLocations.AsNoTracking()
                .Where(l => l.User_Id == userId)
                .OrderBy(l => l.Location_Code)
                .Select(l => new { l.Location_Code, l.Is_Default })
                .ToList();

            var branchCode = user.Branch_ID is null
                ? null
                : db.Branches.AsNoTracking()
                    .Where(branch => branch.BranchID == user.Branch_ID)
                    .Select(branch => branch.Code)
                    .FirstOrDefault();

            return new UserAccess
            {
                UserId = user.Id,
                UserName = user.UserName ?? "",
                DisplayName = user.DisplayName,
                BranchId = user.Branch_ID,
                BranchCode = branchCode,
                IsActive = user.Is_Active,
                RoleCodes = roleCodes,
                Permissions = permissions,
                LocationCodes = locations.Select(l => l.Location_Code).ToList(),
                DefaultLocationCode = locations.FirstOrDefault(l => l.Is_Default)?.Location_Code
                    ?? locations.FirstOrDefault()?.Location_Code
            };
        }
    }
}
