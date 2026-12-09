namespace CARDIS.ViewModels
{
    /// <summary>
    /// The one question asked before a document exists: at which of the user's locations is it
    /// being made. The branch comes from the user and cannot be chosen; the location decides
    /// the number series, and once the document is created it no longer changes.
    ///
    /// A user with a single location never sees this page - their document is created straight
    /// away at that location.
    /// </summary>
    public class NewDocumentViewModel
    {
        public string Controller { get; set; } = "";

        public string DocumentType { get; set; } = "";

        /// <summary>E.g. "Sales Order".</summary>
        public string Caption { get; set; } = "";

        public string? BranchCode { get; set; }

        public IReadOnlyList<string> Locations { get; set; } = Array.Empty<string>();

        public string? SelectedLocation { get; set; }
    }
}
