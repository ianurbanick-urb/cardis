namespace CARDIS.ViewModels
{
    public class NavMenuGroupViewModel
    {
        public string GroupName { get; set; } = "";
        public List<NavMenuItemViewModel> Items { get; set; } = new();
    }

    public class NavMenuItemViewModel
    {
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string Controller { get; set; } = "";
        public string Action { get; set; } = "";
        public Dictionary<string, string> RouteValues { get; set; } = new();
        public string Icon { get; set; } = "bi-circle";
        public bool IsActive { get; set; }
    }
}
