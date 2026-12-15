namespace CARDIS.ViewModels
{
    /// <summary>
    /// What one run of the Rezervovat button did, line by line. Carried back to the card in
    /// TempData, because the card is where the user is looking - a result page would take
    /// them away from the document they are working on.
    ///
    /// A line that failed is kept apart from a line that simply could not be reserved: the
    /// first is something going wrong, the second is the document being what it is.
    /// </summary>
    public class ReservationActionSummary
    {
        /// <summary>The mode as the user picked it, for the heading.</summary>
        public string Mode { get; set; } = "";

        public string ModeLabel { get; set; } = "";

        /// <summary>How many lines the action considered.</summary>
        public int LinesConsidered { get; set; }

        public List<ReservationActionLine> Lines { get; set; } = new();

        /// <summary>Lines left alone, each with the reason, so nothing goes silently.</summary>
        public List<ReservationActionSkip> Skipped { get; set; } = new();

        /// <summary>Lines the service refused, which does not stop the other lines.</summary>
        public List<ReservationActionSkip> Errors { get; set; } = new();

        public decimal TotalFromStock => Lines.Sum(l => l.FromStock);

        public decimal TotalFromPurchase => Lines.Sum(l => l.FromPurchase);

        public decimal TotalToWorksheet => Lines.Sum(l => l.ToWorksheet);

        public decimal TotalNotCovered => Lines.Sum(l => l.NotCovered);

        public int TotalCanceled => Lines.Sum(l => l.CanceledCount);

        public bool AnythingHappened => Lines.Count > 0;
    }

    public class ReservationActionLine
    {
        public int Line_No { get; set; }

        public string? Item_No { get; set; }

        public decimal FromStock { get; set; }

        public decimal FromPurchase { get; set; }

        public decimal ToWorksheet { get; set; }

        public decimal NotCovered { get; set; }

        /// <summary>Which purchase orders the goods were taken from, for the summary.</summary>
        public List<string> PurchaseOrders { get; set; } = new();

        /// <summary>The worksheet line the uncovered part landed on, when it did.</summary>
        public string? Worksheet_Code { get; set; }

        public int? Worksheet_Line_No { get; set; }

        /// <summary>For a cancel: how many entries changed and how much they freed.</summary>
        public int CanceledCount { get; set; }

        public decimal CanceledQuantity { get; set; }
    }

    public class ReservationActionSkip
    {
        public int Line_No { get; set; }

        public string? Item_No { get; set; }

        public string Reason { get; set; } = "";
    }
}
