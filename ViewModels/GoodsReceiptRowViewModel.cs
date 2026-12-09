namespace CARDIS.ViewModels
{
    public class GoodsReceiptRowViewModel
    {
        public string Order_No { get; set; } = "";
        public string? Buy_from_Vendor_No { get; set; }
        public string? Buy_from_Vendor_Name { get; set; }
        public string? Status { get; set; }
        public string? Location_Code { get; set; }
        public int Line_Count { get; set; }
        public decimal Outstanding_Quantity { get; set; }
        public DateOnly? Expected_Receipt_Date { get; set; }
    }
}
