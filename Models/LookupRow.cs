namespace CARDIS.Models
{
    /// <summary>
    /// One suggestion. Every lookup, whatever table it reads, is reduced to this shape so
    /// the type-ahead and the search window can be written once.
    ///
    /// Settable properties rather than a positional record on purpose: EF Core composes
    /// Where and OrderBy over a member-init projection, which is what lets the ordering and
    /// paging below run in SQL instead of in memory.
    /// </summary>
    public class LookupRow
    {
        public string Code { get; set; } = "";

        public string? Description { get; set; }

        /// <summary>
        /// The second fact a user needs to tell two similar records apart - the part's
        /// group, the customer's city, the vehicle's make and model.
        /// </summary>
        public string? Extra { get; set; }

        /// <summary>A third, used where one is not enough (licence plate).</summary>
        public string? Extra2 { get; set; }

        /// <summary>
        /// A number the row carries, such as stock on hand. Kept numeric rather than
        /// formatted into Extra so the database never has to cast it and the browser can
        /// format it to the page's taste.
        /// </summary>
        public decimal? Number { get; set; }

        /// <summary>
        /// True for a row offered from somewhere other than the table itself - a part in
        /// the manufacturer's catalogue that this dealer does not stock yet. Picking one
        /// creates the record first, so the browser has to tell them apart.
        /// </summary>
        public bool IsCatalogue { get; set; }
    }

    public enum LookupMode
    {
        /// <summary>Type-ahead field with a search window behind it.</summary>
        Lookup,

        /// <summary>A plain select - the table is short enough to show whole.</summary>
        Select
    }
}
