namespace CARDIS.Services
{
    /// <summary>How a feed item's status badge reads; the colours live in site.css.</summary>
    public enum HomeStatusKind
    {
        /// <summary>Green - the goods are on stock, it can go out.</summary>
        Ready,

        /// <summary>Yellow - waiting for something.</summary>
        Waiting,

        /// <summary>Red - past its date.</summary>
        Overdue,

        /// <summary>Blue - the goods arrived.</summary>
        Received,

        /// <summary>Grey - nothing to act on.</summary>
        Muted
    }

    /// <summary>One line of the home feed.</summary>
    public record HomeFeedItem(
        string Icon,
        string Title,
        string Meta,
        HomeStatusKind StatusKind,
        string StatusText,
        string? ActionText,
        string? ActionUrl,
        bool IsOverdue);

    /// <summary>Czech counts need the noun declined, so the feed does not read "1 dní".</summary>
    public static class CzechCounts
    {
        public static string Days(int count) => count switch
        {
            1 => "1 den",
            >= 2 and <= 4 => $"{count} dny",
            _ => $"{count} dní"
        };

        public static string Rows(int count) => count switch
        {
            1 => "1 řádek",
            >= 2 and <= 4 => $"{count} řádky",
            _ => $"{count} řádků"
        };
    }

    /// <summary>
    /// A block of the home feed. One implementation per Home_Widget row, matched by Code -
    /// which widgets a role actually sees comes from Role_Home_Widget, not from this list.
    /// </summary>
    public interface IHomeWidget
    {
        /// <summary>Matches Home_Widget.Code.</summary>
        string Code { get; }

        /// <summary>Nakup / Prodej / Servis.</summary>
        string Category { get; }

        /// <summary>
        /// What this block lists for the given day. Items marked IsOverdue are shown in the
        /// fixed "Po termínu" strip instead of the day's section, so a widget that reports
        /// overdue work returns the same items whatever day is selected.
        /// </summary>
        Task<IReadOnlyList<HomeFeedItem>> GetItemsAsync(DateOnly date);
    }
}
