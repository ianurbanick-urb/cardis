namespace CARDIS.ViewModels
{
    /// <summary>
    /// The "Načíst řádky příjmů" picker for a purchase invoice: everything of this vendor's
    /// that is waiting to be billed - received goods on one side, order lines that are never
    /// received (Account) on the other.
    /// </summary>
    public class PurchaseInvoiceReceiptLinesViewModel
    {
        public string Invoice_No { get; set; } = "";
        public string? Buy_from_Vendor_No { get; set; }
        public string? Buy_from_Vendor_Name { get; set; }

        /// <summary>
        /// True when the invoice has no vendor yet. The picker then shows every vendor's open
        /// receipts and the one picked decides whose invoice this becomes.
        /// </summary>
        public bool Vendor_Open { get; set; }

        public string? Filter_Vendor_No { get; set; }
        public string? Filter_Order_No { get; set; }
        public string? Filter_Receipt_No { get; set; }
        public string? Filter_Item_No { get; set; }
        public DateOnly? Filter_From_Date { get; set; }
        public DateOnly? Filter_To_Date { get; set; }

        public List<OpenReceiptLineViewModel> ReceiptLines { get; set; } = new();
        public List<OpenOrderLineViewModel> DirectOrderLines { get; set; } = new();
    }

    public class OpenReceiptLineViewModel
    {
        public string Receipt_No { get; set; } = "";
        public int Line_No { get; set; }
        public DateOnly? Posting_Date { get; set; }
        public string? Vendor_Shipment_No { get; set; }
        public string? Order_No { get; set; }
        public int? Order_Line_No { get; set; }
        public string? No_ { get; set; }
        public string? Description { get; set; }
        public string? Unit_of_Measure { get; set; }
        public string? Location_Code { get; set; }
        public decimal? Quantity { get; set; }
        public decimal Quantity_Invoiced { get; set; }

        /// <summary>Claimed by lines of other drafts that already point here.</summary>
        public decimal Quantity_On_Drafts { get; set; }

        /// <summary>Received, less invoiced, less what other drafts have taken.</summary>
        public decimal Open_Quantity { get; set; }

        public string? Buy_from_Vendor_No { get; set; }
        public decimal? Direct_Unit_Cost { get; set; }
    }

    public class OpenOrderLineViewModel
    {
        public string Order_No { get; set; } = "";
        public int Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Description { get; set; }
        public string? Unit_of_Measure { get; set; }
        public decimal? Quantity { get; set; }
        public decimal Quantity_Invoiced { get; set; }
        public decimal Open_Quantity { get; set; }
        public decimal? Direct_Unit_Cost { get; set; }
    }
}
