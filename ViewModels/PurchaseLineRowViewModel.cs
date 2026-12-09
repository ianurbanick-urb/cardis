namespace CARDIS.ViewModels
{
    public class PurchaseLineRowViewModel
    {
        public int Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Description { get; set; }
        public string? Location_Code { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? Direct_Unit_Cost { get; set; }
        public string? Product_Group_Code { get; set; }
        public string? Unit_of_Measure { get; set; }
        public decimal? VAT_Percent { get; set; }
        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        public DateOnly? Expected_Receipt_Date { get; set; }

        // Receipt tracking, in the BC sense: how much of the line has physically arrived, how
        // much the vendor has billed, and what is received but not invoiced yet.
        public decimal? Quantity_Received { get; set; }
        public decimal? Quantity_Invoiced { get; set; }
        public decimal? Qty_Rcd_Not_Invoiced { get; set; }
        public string? Receipt_No { get; set; }
        public int? Receipt_Line_No { get; set; }
    }
}
