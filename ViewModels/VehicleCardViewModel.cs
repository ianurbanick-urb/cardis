using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class VehicleCardViewModel
    {
        public string? OriginalVIN { get; set; }

        [Required]
        public string VIN { get; set; } = "";

        public string? Vehicle_Status { get; set; }
        public string? Model_No { get; set; }
        public string? Search_Description { get; set; }
        public string? Type { get; set; }
        public string? Vendor_No { get; set; }
        public decimal? Net_Weight { get; set; }
        public bool Blocked { get; set; }
        public string? Location_Code { get; set; }
        public string? Gen_Prod_Posting_Group { get; set; }
        public string? VAT_Prod_Posting_Group { get; set; }
        public string? Country_of_Origin_Code { get; set; }
        public string? No_Series { get; set; }
        public string? Department_Code { get; set; }
        public string? Make_Code { get; set; }
        public string? Variant_Code { get; set; }
        public string? Customer_No { get; set; }
        public string? License_No { get; set; }
        public decimal? Mileage { get; set; }
        public DateOnly? Prod_Year { get; set; }
        public DateOnly? Initial_Registration { get; set; }
    }
}
