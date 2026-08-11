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
        public decimal? Amount { get; set; }
    }
}
