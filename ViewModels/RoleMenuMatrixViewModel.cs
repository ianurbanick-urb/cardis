namespace CARDIS.ViewModels
{
    /// <summary>The "Role a menu" matrix: menu items down, roles across.</summary>
    public class RoleMenuMatrixViewModel
    {
        public List<RoleColumnViewModel> Roles { get; set; } = new();
        public List<RoleMenuGroupViewModel> Groups { get; set; } = new();
    }

    public class RoleColumnViewModel
    {
        public string Code { get; set; } = "";
        public string? Description { get; set; }
    }

    public class RoleMenuGroupViewModel
    {
        public string GroupName { get; set; } = "";
        public List<RoleMenuRowViewModel> Rows { get; set; } = new();
    }

    public class RoleMenuRowViewModel
    {
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Controller { get; set; }
        public string? Action { get; set; }

        /// <summary>Not drawn in the left menu (the settings pages live in the Setup hub).</summary>
        public bool Hidden { get; set; }

        public HashSet<string> AssignedRoles { get; set; } = new();
    }
}
