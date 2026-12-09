namespace CARDIS.ViewModels
{
    /// <summary>
    /// The "Role a práva" matrix: one row per permission, one column per role, a checkbox in
    /// every cell. Rows are grouped by the area of the permission so the table stays readable.
    /// </summary>
    public class RolePermissionMatrixViewModel
    {
        public List<RoleColumnViewModel> Roles { get; set; } = new();
        public List<PermissionAreaViewModel> Areas { get; set; } = new();
        public int PermissionCount => Areas.Sum(area => area.Permissions.Count);
    }

    public class RoleColumnViewModel
    {
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
    }

    public class PermissionAreaViewModel
    {
        public string Area { get; set; } = "";
        public List<PermissionRowViewModel> Permissions { get; set; } = new();
    }

    public class PermissionRowViewModel
    {
        public string Code { get; set; } = "";
        public string? Description { get; set; }

        /// <summary>The roles that currently hold this permission.</summary>
        public HashSet<string> RoleCodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
