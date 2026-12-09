using CARDIS.Models;

namespace CARDIS.Services
{
    /// <summary>
    /// Which roles the current user holds. There is no login yet, so the implementation reads
    /// a development-only cookie set by the role switch in the top bar; once authentication
    /// arrives, only this interface's implementation changes.
    /// </summary>
    public interface ICurrentRoleService
    {
        /// <summary>The roles held, never empty - it falls back to the default role.</summary>
        IReadOnlyList<string> GetRoleCodes();

        bool HasRole(string roleCode);
    }

    public class CookieCurrentRoleService : ICurrentRoleService
    {
        /// <summary>Development-only: the role switch writes the selected roles here.</summary>
        public const string CookieName = "cardis_dev_roles";

        /// <summary>Without a cookie the app behaves as the administrator, i.e. shows everything.</summary>
        public const string DefaultRoleCode = "ADMIN";

        private readonly IHttpContextAccessor _httpContextAccessor;

        public CookieCurrentRoleService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public IReadOnlyList<string> GetRoleCodes()
        {
            var raw = _httpContextAccessor.HttpContext?.Request.Cookies[CookieName];

            if (string.IsNullOrWhiteSpace(raw))
            {
                return new[] { DefaultRoleCode };
            }

            var codes = raw
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(code => code.ToUpperInvariant())
                .Distinct()
                .ToArray();

            return codes.Length == 0 ? new[] { DefaultRoleCode } : codes;
        }

        public bool HasRole(string roleCode) =>
            GetRoleCodes().Any(code => string.Equals(code, roleCode, StringComparison.OrdinalIgnoreCase));
    }
}
