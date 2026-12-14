using CARDIS.Models;
using CARDIS.Services;

namespace CARDIS.ViewModels
{
    /// <summary>
    /// Everything the reservation overview draws: the filtered list, one entry opened in
    /// detail, the answer of the availability calculation, and the result of the last test
    /// action. A temporary diagnostic page, so it carries all four at once rather than being
    /// split into pages that would have to be navigated between.
    /// </summary>
    public class ReservationsViewModel
    {
        // ---- filters ----
        public string ItemNo { get; set; } = "";
        public string DocumentNo { get; set; } = "";
        public string Status { get; set; } = "";
        public string Type { get; set; } = "";

        public IReadOnlyList<ReservationListRow> Entries { get; set; } = Array.Empty<ReservationListRow>();

        /// <summary>How many rows matched before the display limit cut the list short.</summary>
        public int TotalCount { get; set; }

        public int DisplayLimit { get; set; }

        // ---- one entry, opened ----
        public ReservationDetailViewModel? Detail { get; set; }

        // ---- availability form ----
        public string AvailabilityItemNo { get; set; } = "";
        public string AvailabilityLocationCode { get; set; } = "";
        public ReservationAvailability? Availability { get; set; }

        // ---- test form ----
        public string TestDocumentNo { get; set; } = "";
        public int? TestLineNo { get; set; }
        public string TestMode { get; set; } = ReservationMode.Auto;
        public decimal? TestQuantity { get; set; }

        // ---- consistency ----
        public bool ConsistencyChecked { get; set; }
        public IReadOnlyList<ReservationConsistencyIssue> Issues { get; set; }
            = Array.Empty<ReservationConsistencyIssue>();

        // ---- what the signed-in user may do here ----
        public bool CanReserve { get; set; }
        public bool CanCancel { get; set; }
        public bool CanEditLines { get; set; }
    }

    /// <summary>One line of the overview grid.</summary>
    public class ReservationListRow
    {
        public int Entry_No { get; set; }
        public string Status { get; set; } = "";
        public string Reservation_Type { get; set; } = "";
        public string Item_No { get; set; } = "";
        public string? Item_Description { get; set; }
        public string Location_Code { get; set; } = "";
        public decimal Quantity { get; set; }
        public string Source_Type { get; set; } = "";
        public string Source_Document_No { get; set; } = "";
        public int Source_Line_No { get; set; }

        /// <summary>The supply in one string - the layer, or the order and its line.</summary>
        public string Supply { get; set; } = "";

        public DateTime Created_Date { get; set; }
        public string? Created_By { get; set; }
    }

    /// <summary>
    /// One entry in full, with the quantities of the things it points at, so it is possible to
    /// see at a glance whether the cached columns agree with it.
    /// </summary>
    public class ReservationDetailViewModel
    {
        public ReservationEntry Entry { get; set; } = new();
        public string? Item_Description { get; set; }

        /// <summary>Of the demand line: ordered, shipped and the cached reserved sum.</summary>
        public decimal? Line_Quantity { get; set; }
        public decimal? Line_Quantity_Shipped { get; set; }
        public decimal? Line_Reserved_Quantity { get; set; }

        /// <summary>Of a Stock entry's layer.</summary>
        public decimal? Layer_Remaining_Quantity { get; set; }
        public decimal? Layer_Reserved_Quantity { get; set; }
        public DateOnly? Layer_Posting_Date { get; set; }

        /// <summary>Of a PurchaseLine entry's order line.</summary>
        public decimal? Supply_Outstanding_Quantity { get; set; }
        public decimal? Supply_Reserved_Quantity { get; set; }
        public DateOnly? Supply_Expected_Receipt_Date { get; set; }

        /// <summary>Entries made out of this one, and the one it came from.</summary>
        public IReadOnlyList<int> Child_Entry_Nos { get; set; } = Array.Empty<int>();

        /// <summary>
        /// The whole promise read end to end: where it started, every re-pointing since, and
        /// how it ended. Oldest first. A stock reservation that began life waiting for a
        /// purchase order shows that order here, which is the question the warehouse actually
        /// asks - "where did these goods come from, and who were they always for".
        /// </summary>
        public IReadOnlyList<ReservationChainStep> Chain { get; set; }
            = Array.Empty<ReservationChainStep>();
    }

    /// <summary>One link of the Parent_Entry_No chain, as the detail draws it.</summary>
    public class ReservationChainStep
    {
        public int Entry_No { get; set; }
        public int? Parent_Entry_No { get; set; }
        public string Status { get; set; } = "";
        public string Reservation_Type { get; set; } = "";
        public decimal Quantity { get; set; }

        /// <summary>The supply in one string - the layer, or the order and its line.</summary>
        public string Supply { get; set; } = "";

        public DateTime Status_Changed_Date { get; set; }
        public string? Status_Changed_By { get; set; }

        /// <summary>How deep below the oldest ancestor this link sits, for the indent.</summary>
        public int Depth { get; set; }

        /// <summary>The entry the detail is open on - highlighted in the chain.</summary>
        public bool Is_Current { get; set; }
    }
}
