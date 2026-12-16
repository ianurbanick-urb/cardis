using CARDIS.Models;

namespace CARDIS.ViewModels
{
    /// <summary>
    /// The confirmation step: what pressing "Zpracovat" would make, and what it would leave
    /// behind. Nothing is written until the user says yes, so the orders here are a
    /// forecast - a line somebody edits meanwhile is re-checked under the lock.
    /// </summary>
    public class WorksheetProcessPreviewViewModel
    {
        public string Worksheet_Code { get; set; } = "";

        public string? Worksheet_Description { get; set; }

        /// <summary>
        /// The lines this would run on, always spelled out - when nothing was ticked these
        /// are the lines the filter was showing, not "everything", because everything is not
        /// what the button offered.
        /// </summary>
        public List<int> Line_Nos { get; set; } = new();

        /// <summary>True when the user ticked lines, false when the filter decided the scope.</summary>
        public bool Ticked { get; set; }

        public string? Filter_Vendor_No { get; set; }

        public string? Filter_Purch_Order_Type { get; set; }

        public string? Filter_Item_No { get; set; }

        public string? Filter_Location_Code { get; set; }

        public CARDIS.Services.WorksheetProcessResult Result { get; set; } = new();
    }

    /// <summary>What processing actually did, shown once and then gone.</summary>
    public class WorksheetProcessResultViewModel
    {
        public string Worksheet_Code { get; set; } = "";

        public CARDIS.Services.WorksheetProcessResult Result { get; set; } = new();
    }

    /// <summary>
    /// The requirement worksheet as the buyer reads it: which worksheet, the lines in it, and
    /// what they add up to per vendor - because the question being answered is "what do I put
    /// on an order to this vendor today".
    /// </summary>
    public class RequirementWorksheetViewModel
    {
        public string Worksheet_Code { get; set; } = "";

        public string? Worksheet_Description { get; set; }

        public string? Worksheet_Location_Code { get; set; }

        public string? Default_Order_Type { get; set; }

        /// <summary>Only the worksheets of locations this user may work at.</summary>
        public List<RequirementWorksheetChoice> Worksheets { get; set; } = new();

        public List<RequirementWorksheetLineViewModel> Lines { get; set; } = new();

        public List<RequirementVendorTotal> VendorTotals { get; set; } = new();

        public List<PurchOrderType> OrderTypes { get; set; } = new();

        // ---- filters ----
        public string? Filter_Vendor_No { get; set; }

        /// <summary>Set when the vendor filter means "the lines nobody has a vendor for".</summary>
        public bool Filter_No_Vendor { get; set; }

        public string? Filter_Purch_Order_Type { get; set; }

        public string? Filter_Item_No { get; set; }

        /// <summary>Lines of this location only; a worksheet may carry a stray one.</summary>
        public string? Filter_Location_Code { get; set; }

        /// <summary>The locations the filter may offer.</summary>
        public List<Location> Locations { get; set; } = new();

        /// <summary>Vendors that actually appear in this worksheet, for the filter.</summary>
        public List<RequirementVendorChoice> VendorChoices { get; set; } = new();

        public bool CanEdit { get; set; }

        /// <summary>Whether this user may turn lines into purchase orders.</summary>
        public bool CanProcess { get; set; }

        /// <summary>How many lines matched before the display limit cut the list short.</summary>
        public int TotalCount { get; set; }

        public int DisplayLimit { get; set; }
    }

    public class RequirementWorksheetChoice
    {
        public string Code { get; set; } = "";
        public string? Description { get; set; }
        public string? Location_Code { get; set; }
    }

    public class RequirementVendorChoice
    {
        public string No_ { get; set; } = "";
        public string? Name { get; set; }
    }

    public class RequirementWorksheetLineViewModel
    {
        public int Line_No { get; set; }
        public string? Item_No { get; set; }
        public string? Description { get; set; }
        public string? Make_Code { get; set; }
        public string? Location_Code { get; set; }
        public string? Unit_of_Measure { get; set; }
        public decimal Reserved_Quantity { get; set; }
        public decimal Extra_Quantity { get; set; }
        public decimal Quantity { get; set; }
        public string? Vendor_No { get; set; }
        public string? Vendor_Name { get; set; }
        public string? Purch_Order_Type { get; set; }
        public DateOnly? Needed_Date { get; set; }
        public decimal? Unit_Cost { get; set; }
        public string? Source { get; set; }

        /// <summary>Nobody to order from is a gap the page points at, not a quiet blank.</summary>
        public bool Vendor_Missing => string.IsNullOrWhiteSpace(Vendor_No);
    }

    public class RequirementVendorTotal
    {
        public string? Vendor_No { get; set; }
        public string? Vendor_Name { get; set; }
        public int Line_Count { get; set; }
        public decimal Quantity { get; set; }
        public decimal Amount { get; set; }
    }

    /// <summary>
    /// The reservations behind one worksheet line - which sales orders are waiting on it.
    /// Opened from the Reserved column, because "who is this for" is the question that decides
    /// whether a line may be touched.
    /// </summary>
    public class RequirementWorksheetReservationsViewModel
    {
        public string Worksheet_Code { get; set; } = "";
        public int Line_No { get; set; }
        public string? Item_No { get; set; }
        public string? Description { get; set; }
        public decimal Reserved_Quantity { get; set; }
        public List<RequirementWorksheetReservationRow> Rows { get; set; } = new();
    }

    public class RequirementWorksheetReservationRow
    {
        public int Entry_No { get; set; }
        public string Status { get; set; } = "";
        public string Source_Type { get; set; } = "";
        public string Source_Document_No { get; set; } = "";
        public int Source_Line_No { get; set; }
        public decimal Quantity { get; set; }
        public string? Customer_No { get; set; }
        public string? Customer_Name { get; set; }
        public string? Created_By { get; set; }
        public DateTime Created_Date { get; set; }
        public string? Status_Changed_By { get; set; }
        public DateTime Status_Changed_Date { get; set; }
    }
}
