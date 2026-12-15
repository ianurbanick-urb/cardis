namespace CARDIS.ViewModels
{
    /// <summary>
    /// Every reservation entry one sales order line ever had - open, closed and canceled -
    /// with the chain each belongs to. The closed and canceled ones are the point: an entry
    /// is never deleted, so this window is where "who promised this, and what became of it"
    /// gets answered.
    /// </summary>
    public class SalesLineReservationsViewModel
    {
        public string Document_No { get; set; } = "";

        public int Line_No { get; set; }

        public string? Item_No { get; set; }

        public string? Description { get; set; }

        public string? Location_Code { get; set; }

        public decimal? Quantity { get; set; }

        public decimal? Quantity_Shipped { get; set; }

        public decimal Reserved_Quantity { get; set; }

        public decimal Outstanding => System.Math.Max(0m, (Quantity ?? 0m) - (Quantity_Shipped ?? 0m));

        public List<SalesLineReservationRow> Entries { get; set; } = new();

        /// <summary>Whether anything here could be canceled - drives the button.</summary>
        public bool HasOpenEntries => Entries.Any(e => e.Status == Models.ReservationStatus.Open);

        public bool CanCancelReservation { get; set; }
    }

    public class SalesLineReservationRow
    {
        public int Entry_No { get; set; }

        public int? Parent_Entry_No { get; set; }

        public string Status { get; set; } = "";

        public string Reservation_Type { get; set; } = "";

        public decimal Quantity { get; set; }

        /// <summary>The supply in one string, as the diagnostic page spells it.</summary>
        public string Supply { get; set; } = "";

        public string? Created_By { get; set; }

        public DateTime Created_Date { get; set; }

        public string? Status_Changed_By { get; set; }

        public DateTime Status_Changed_Date { get; set; }

        /// <summary>
        /// The chain this entry sits in, oldest ancestor first. Shown collapsed under the
        /// row so the common case - one entry, no chain - does not pay for the rare one.
        /// </summary>
        public IReadOnlyList<ReservationChainStep> Chain { get; set; } = Array.Empty<ReservationChainStep>();
    }
}
