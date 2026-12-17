namespace CARDIS.ViewModels
{
    /// <summary>
    /// The bar at the top of a document card: what the document is, who it is for, what
    /// state it is in, and everything that acts on the document as a whole.
    ///
    /// Nothing here is sales-specific. A purchase order builds the same object with its
    /// vendor in <see cref="PartyName"/>, which is the point: the title and the buttons are
    /// the part of a card that every document type repeats word for word.
    ///
    /// Actions that act on the <em>lines</em> do not belong here - they go in
    /// <see cref="DocumentLinesViewModel.Toolbar"/>, above the table they work on.
    /// </summary>
    public class DocumentTitleBarViewModel
    {
        /// <summary>E.g. "Prodejní objednávka".</summary>
        public string Caption { get; set; } = "";

        public string DocumentNo { get; set; } = "";

        /// <summary>The customer or vendor the document is for; null draws <see cref="PartyMissing"/>.</summary>
        public string? PartyName { get; set; }

        /// <summary>What stands in the title when the document has no partner yet.</summary>
        public string PartyMissing { get; set; } = "partner nevybrán";

        public DocumentStatusChip? Status { get; set; }

        /// <summary>Draws the "Ukládám… / Uloženo" text; off when the card cannot be edited.</summary>
        public bool ShowSaveStatus { get; set; }

        public List<DocumentActionViewModel> Actions { get; set; } = new();

        /// <summary>"Prodejní objednávka SO00031 – Kytky Plzeň s.r.o."</summary>
        public string Heading =>
            $"{Caption} {DocumentNo} – {(string.IsNullOrWhiteSpace(PartyName) ? PartyMissing : PartyName)}";
    }

    /// <summary>
    /// The small state label beside the title. <see cref="Variant"/> is a CARDIS chip
    /// suffix (see cardis-chip-* in document-card.css), not a Bootstrap one, so the states
    /// of a document read the same wherever they are drawn.
    /// </summary>
    public sealed record DocumentStatusChip(string Text, string Variant);

    /// <summary>
    /// One row's cover, for the small partial both the table and UpdateLine render it with.
    /// </summary>
    public sealed record DocumentLineCoverViewModel(
        SalesInvoiceLineRowViewModel Line, string Controller, string DocumentNo);

    /// <summary>One read-only fact on a header: a label above a value, not a field.</summary>
    public sealed record DocumentFact(string Label, string? Value)
    {
        public string Display => string.IsNullOrWhiteSpace(Value) ? "—" : Value!;
    }

    /// <summary>
    /// The lines panel of a document card: the toolbar above the table, the rows, and where
    /// a change to a row is posted.
    ///
    /// The urls are named rather than built in the view, because the same table serves any
    /// document whose controller offers the three line actions. A card that wants the table
    /// without editing simply leaves <see cref="Editable"/> off.
    /// </summary>
    public class DocumentLinesViewModel
    {
        public string Caption { get; set; } = "Řádky";

        public string DocumentType { get; set; } = "";
        public string DocumentNo { get; set; } = "";

        /// <summary>The controller that owns AddLine / UpdateLine / DeleteLine.</summary>
        public string Controller { get; set; } = "";

        /// <summary>Whether rows may be changed at all - a converted document says no.</summary>
        public bool Editable { get; set; }

        /// <summary>Whether a row may be deleted; a separate right from editing one.</summary>
        public bool CanDelete { get; set; }

        /// <summary>Draws the tick column, for an action that works on picked rows.</summary>
        public bool ShowSelection { get; set; }

        /// <summary>Draws the "Rezervace a krytí" column.</summary>
        public bool ShowCoverage { get; set; }

        public List<SalesInvoiceLineRowViewModel> Rows { get; set; } = new();

        /// <summary>Buttons above the table - the ones that act on rows, not the document.</summary>
        public List<DocumentActionViewModel> Toolbar { get; set; } = new();

        /// <summary>The types the insert row offers, in the order it offers them.</summary>
        public IReadOnlyList<string> LineTypes { get; set; } = Array.Empty<string>();

        /// <summary>What the insert row starts on - the server's answer, not the card's.</summary>
        public string DefaultLineType { get; set; } = "";

        /// <summary>What the insert row's quantity box starts at.</summary>
        public decimal? DefaultQuantity { get; set; }

        /// <summary>Context the line lookups need: the header's groups, location and pricing.</summary>
        public string? GeneralGroupCode { get; set; }
        public string? LocationCode { get; set; }
        public string? SalesPriceGroup { get; set; }

        /// <summary>The totals the panel above has to be told about after a change.</summary>
        public decimal? Amount { get; set; }
        public decimal? AmountIncludingVAT { get; set; }

        /// <summary>
        /// What the document is priced in. Carried with the rows because the totals are
        /// spelled out where they are sent back from, and "33 024,00" without a currency
        /// is a number, not an amount.
        /// </summary>
        public string? CurrencyCode { get; set; }

        /// <summary>How many rows a toolbar action would consider when nothing is ticked.</summary>
        public int SelectableCount => Rows.Count(r => r.Reservable);

        /// <summary>
        /// How many columns the table has, counted rather than written down: the insert row
        /// spans them all, and a number that has drifted leaves its fields under the wrong
        /// headings.
        /// </summary>
        public int ColumnCount =>
            (ShowSelection ? 1 : 0)   // tick
            + 1                       // expander
            + 7                       // type, no, description, unit, quantity, price, discount
            + 1                       // amount
            + (ShowCoverage ? 1 : 0)  // reservation and cover
            + 1;                      // bin
    }
}
