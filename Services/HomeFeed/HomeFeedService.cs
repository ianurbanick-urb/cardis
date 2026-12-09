using CARDIS.Data;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    public record HomeFeedSection(string Code, string Title, string Category, List<HomeFeedItem> Items);

    public class HomeFeedResult
    {
        public DateOnly Date { get; set; }
        public string Category { get; set; } = HomeFeedService.AllCategories;

        /// <summary>Day sections, in the order the role has its widgets configured.</summary>
        public List<HomeFeedSection> Sections { get; set; } = new();

        /// <summary>Everything past its date, whatever day is selected.</summary>
        public List<HomeFeedItem> Overdue { get; set; } = new();

        /// <summary>Per-category counts for the selected day, plus the "Vse" total.</summary>
        public Dictionary<string, int> Counts { get; set; } = new();

        /// <summary>Categories the role has no widget for are shown greyed out.</summary>
        public HashSet<string> AvailableCategories { get; set; } = new();
    }

    /// <summary>
    /// Builds the home feed: takes the widgets the current role has configured, asks each one
    /// for the selected day, and splits what comes back into the day's sections and the
    /// overdue strip.
    /// </summary>
    public class HomeFeedService
    {
        public const string AllCategories = "Vse";

        public static readonly string[] Categories = { "Nakup", "Prodej", "Servis" };

        private readonly CardisDbContext _context;
        private readonly ICurrentRoleService _currentRoleService;
        private readonly IEnumerable<IHomeWidget> _widgets;

        public HomeFeedService(
            CardisDbContext context,
            ICurrentRoleService currentRoleService,
            IEnumerable<IHomeWidget> widgets)
        {
            _context = context;
            _currentRoleService = currentRoleService;
            _widgets = widgets;
        }

        /// <summary>The widgets configured for the current user's roles, in their configured order.</summary>
        public async Task<List<(string Code, string Title, string Category)>> GetConfiguredWidgetsAsync()
        {
            var roleCodes = _currentRoleService.GetRoleCodes().ToList();

            var rows = await (
                from assignment in _context.RoleHomeWidgets
                join widget in _context.HomeWidgets on assignment.Widget_Code equals widget.Code
                where roleCodes.Contains(assignment.Role_Code)
                orderby assignment.Sort_Order, widget.Code
                select new { widget.Code, Title = widget.Title ?? widget.Code, Category = widget.Category ?? "" })
                .Distinct()
                .ToListAsync();

            return rows.Select(row => (row.Code, row.Title, row.Category)).ToList();
        }

        public async Task<HomeFeedResult> GetFeedAsync(DateOnly date, string? category)
        {
            var selectedCategory = string.IsNullOrWhiteSpace(category) ? AllCategories : category;

            var configured = await GetConfiguredWidgetsAsync();

            var result = new HomeFeedResult
            {
                Date = date,
                Category = selectedCategory,
                Counts = Categories.ToDictionary(c => c, _ => 0)
            };

            result.Counts[AllCategories] = 0;

            foreach (var (code, title, widgetCategory) in configured)
            {
                var implementation = _widgets.FirstOrDefault(w => w.Code == code);

                if (implementation == null)
                {
                    // Configured in the DB but not implemented (yet) - skipped rather than
                    // breaking the page, so a new Home_Widget row can be seeded ahead of its code.
                    continue;
                }

                result.AvailableCategories.Add(widgetCategory);

                var items = await implementation.GetItemsAsync(date);

                var overdue = items.Where(i => i.IsOverdue).ToList();
                var dayItems = items.Where(i => !i.IsOverdue).ToList();

                result.Overdue.AddRange(overdue);

                // Counts are always for every category - the tabs have to show their numbers
                // even while another tab is selected.
                if (result.Counts.ContainsKey(widgetCategory))
                {
                    result.Counts[widgetCategory] += dayItems.Count;
                }

                result.Counts[AllCategories] += dayItems.Count;

                if (dayItems.Count == 0)
                {
                    continue;
                }

                if (selectedCategory != AllCategories && selectedCategory != widgetCategory)
                {
                    continue;
                }

                result.Sections.Add(new HomeFeedSection(code, title, widgetCategory, dayItems));
            }

            return result;
        }
    }
}
