namespace CARDIS.ViewModels
{
    /// <summary>The "Přijmout zboží" form for one purchase order.</summary>
    public class PurchaseReceiveViewModel
    {
        public string Order_No { get; set; } = "";
        public string? Buy_from_Vendor_No { get; set; }
        public string? Buy_from_Vendor_Name { get; set; }
        public string? Location_Code { get; set; }
        public string? Status { get; set; }

        public DateOnly Posting_Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        /// <summary>The vendor's delivery-note number; optional.</summary>
        public string? Vendor_Shipment_No { get; set; }

        public List<PurchaseReceiveLineViewModel> Lines { get; set; } = new();
    }

    public class PurchaseReceiveLineViewModel
    {
        public int Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Description { get; set; }
        public string? Location_Code { get; set; }
        public string? Unit_of_Measure { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? Quantity_Received { get; set; }
        public decimal Outstanding { get; set; }
        public decimal? Direct_Unit_Cost { get; set; }
        public DateOnly? Expected_Receipt_Date { get; set; }

        /// <summary>Pre-filled with everything still outstanding; the user may lower it.</summary>
        public decimal Qty_to_Receive { get; set; }
    }
}
