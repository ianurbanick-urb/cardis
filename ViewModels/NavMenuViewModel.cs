namespace CARDIS.ViewModels
{
    public class NavMenuGroupViewModel
    {
        public string GroupName { get; set; } = "";
        public List<NavMenuItemViewModel> Items { get; set; } = new();

        /// <summary>
        /// The icon the group is drawn as when the menu is a rail of icons. Menu_Item has an
        /// icon per item and none per group, so this is worked out from the group's name and
        /// falls back to the first item's icon - no new column, and a group nobody has
        /// mapped still gets a mark rather than a blank.
        /// </summary>
        public string Icon { get; set; } = "bi-circle";

        /// <summary>
        /// A group with no name and a single item is that item - Setup is one. The rail
        /// draws it as a plain link instead of something to open.
        /// </summary>
        public bool IsSingleLink => string.IsNullOrWhiteSpace(GroupName) && Items.Count == 1;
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
