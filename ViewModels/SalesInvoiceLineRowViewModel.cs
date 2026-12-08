namespace CARDIS.ViewModels
{
    public class SalesInvoiceLineRowViewModel
    {
        public int Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Location_Code { get; set; }
        public string? Description { get; set; }
        public string? Unit_of_Measure { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? Unit_Price { get; set; }
        public string? Product_Group_Code { get; set; }
        public decimal? Line_Amount { get; set; }
        public decimal? VAT_Percent { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
    }
}
