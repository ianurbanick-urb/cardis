namespace CARDIS.ViewModels
{
    /// <summary>
    /// The bar above a document card: the document's caption on the left, the save status and
    /// the actions on the right. Shared by every document card (see Views/Shared/_DocumentActions),
    /// so a card does not spell out its own button markup.
    /// </summary>
    public class DocumentActionsViewModel
    {
        /// <summary>E.g. "Sales Order".</summary>
        public string Caption { get; set; } = "";

        public string DocumentNo { get; set; } = "";

        /// <summary>Shows the "Ukládám… / Uloženo" text; off for documents that cannot be edited.</summary>
        public bool ShowSaveStatus { get; set; }

        public List<DocumentActionViewModel> Actions { get; set; } = new();
    }

    /// <summary>
    /// One button. Either a link (<see cref="Url"/>) or a POST to a controller action
    /// (<see cref="Controller"/> + <see cref="Action"/> + <see cref="FormValues"/>).
    /// </summary>
    public class DocumentActionViewModel
    {
        public string Text { get; set; } = "";

        /// <summary>Bootstrap button class, e.g. "btn-success".</summary>
        public string Style { get; set; } = "btn-secondary";

        public string? Url { get; set; }

        public string? Controller { get; set; }
        public string? Action { get; set; }

        public Dictionary<string, string?> FormValues { get; set; } = new();

        /// <summary>Confirmation question asked before the action runs; null asks nothing.</summary>
        public string? Confirm { get; set; }

        /// <summary>
        /// The action must not run on stale data: the shared script finishes any pending
        /// autosave first and stops the action if that save fails.
        /// </summary>
        public bool WaitsForSave { get; set; }

        /// <summary>
        /// The button is drawn only for users holding this permission - a button nobody is
        /// allowed to press only leads to the 403 page. Empty means everyone sees it.
        /// </summary>
        public string? RequiredPermission { get; set; }

        /// <summary>
        /// The action must not wait for the autosave at all. Deleting is the case: saving a
        /// header that is about to be thrown away is pointless, and a header that will not
        /// save would otherwise keep the user from deleting the document that holds it.
        /// </summary>
        public bool SkipSave { get; set; }

        /// <summary>
        /// Why the action cannot be taken right now. Non-null draws the button dead with this
        /// as its tooltip, instead of letting the user press it to be told no - the reason
        /// comes from the same service the server checks with.
        /// </summary>
        public string? DisabledReason { get; set; }

        /// <summary>A data-test hook, so a check can find this button by name.</summary>
        public string? TestId { get; set; }
    }
}
