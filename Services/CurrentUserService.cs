using System.Security.Claims;

namespace CARDIS.Services
{
    /// <summary>
    /// Who is signed in and what they may do. This is the one place the rest of the application
    /// asks - controllers, the menu and the views all go through it rather than reading claims
    /// or the permission tables themselves.
    /// </summary>
    public interface ICurrentUserService : ICurrentRoleService
    {
        string? UserId { get; }
        string UserName { get; }
        string DisplayName { get; }
        bool IsSignedIn { get; }
        Guid? BranchId { get; }

        /// <summary>The branch code stamped on documents the user creates.</summary>
        string? BranchCode { get; }

        /// <summary>The locations the user may work with.</summary>
        IReadOnlyList<string> GetLocationCodes();
        string? GetDefaultLocationCode();

        bool HasPermission(string permissionCode);

        /// <summary>True when the user has any of the codes - used for "or" checks in views.</summary>
        bool HasAnyPermission(params string[] permissionCodes);

        /// <summary>
        /// Whether the user may work at this location at all - receiving, shipping and posting
        /// ask before they touch stock.
        /// </summary>
        bool IsLocationAllowed(string? locationCode);
    }

    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly PermissionService _permissions;
        private UserAccess? _access;

        public CurrentUserService(IHttpContextAccessor httpContextAccessor, PermissionService permissions)
        {
            _httpContextAccessor = httpContextAccessor;
            _permissions = permissions;
        }

        private UserAccess Access => _access ??= _permissions.GetAccess(UserId);

        public string? UserId =>
            _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        public string UserName => Access.UserName;

        public string DisplayName => Access.DisplayName;

        public bool IsSignedIn => !string.IsNullOrEmpty(UserId);

        public Guid? BranchId => Access.BranchId;

        public string? BranchCode => Access.BranchCode;

        public IReadOnlyList<string> GetRoleCodes() => Access.RoleCodes;

        public bool HasRole(string roleCode) =>
            Access.RoleCodes.Any(code => string.Equals(code, roleCode, StringComparison.OrdinalIgnoreCase));

        public IReadOnlyList<string> GetLocationCodes() => Access.LocationCodes;

        public string? GetDefaultLocationCode() => Access.DefaultLocationCode;

        public bool HasPermission(string permissionCode) => Access.HasPermission(permissionCode);

        public bool HasAnyPermission(params string[] permissionCodes) =>
            permissionCodes.Any(code => Access.HasPermission(code));

        public bool IsLocationAllowed(string? locationCode) =>
            !string.IsNullOrWhiteSpace(locationCode)
            && Access.LocationCodes.Any(code => string.Equals(code, locationCode, StringComparison.OrdinalIgnoreCase));
    }
}
