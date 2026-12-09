namespace CARDIS.Services
{
    /// <summary>
    /// Which roles the current user holds - read from the signed-in account (User_Role), which
    /// is also where the home feed picks the widgets for. Rights are not roles: what a user may
    /// do goes through ICurrentUserService.HasPermission, and this stays only for the places
    /// that genuinely care about the role itself.
    /// </summary>
    public interface ICurrentRoleService
    {
        /// <summary>The roles held; empty when nobody is signed in.</summary>
        IReadOnlyList<string> GetRoleCodes();

        bool HasRole(string roleCode);
    }
}
