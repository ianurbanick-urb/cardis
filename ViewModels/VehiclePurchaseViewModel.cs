using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class VehiclePurchaseViewModel
    {
        [Required]
        public string Vendor_No { get; set; } = "";

        [Required]
        public string Model_Code { get; set; } = "";

        [Required]
        public string VIN { get; set; } = "";

        public decimal? Direct_Unit_Cost { get; set; }
        public DateOnly? Posting_Date { get; set; }
    }
}
