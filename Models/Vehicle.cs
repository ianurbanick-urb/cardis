using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Vehicle")]
    public class Vehicle
    {
        [Key]
        [StringLength(20)]
        public string VIN { get; set; } = "";

        [StringLength(50)]
        public string? Vehicle_Status { get; set; }

        [StringLength(20)]
        public string? Model_No { get; set; }

        public VehicleModel? Model { get; set; }

        [StringLength(50)]
        public string? Search_Description { get; set; }

        [StringLength(50)]
        public string? Type { get; set; }

        [StringLength(20)]
        public string? Vendor_No { get; set; }

        public Vendor? Vendor { get; set; }

        public decimal? Net_Weight { get; set; }

        public bool? Blocked { get; set; }

        public DateOnly? Last_Date_Modified { get; set; }

        [StringLength(20)]
        public string? Location_Code { get; set; }

        public Location? Location { get; set; }

        [StringLength(10)]
        public string? Gen_Prod_Posting_Group { get; set; }

        [StringLength(10)]
        public string? VAT_Prod_Posting_Group { get; set; }

        [StringLength(10)]
        public string? Country_of_Origin_Code { get; set; }

        [StringLength(10)]
        public string? No_Series { get; set; }

        [StringLength(20)]
        public string? Department_Code { get; set; }

        [StringLength(20)]
        public string? Make_Code { get; set; }

        public Make? Make { get; set; }

        [StringLength(10)]
        public string? Variant_Code { get; set; }

        [StringLength(20)]
        public string? Customer_No { get; set; }

        [StringLength(20)]
        public string? License_No { get; set; }

        public decimal? Mileage { get; set; }

        public DateOnly? Prod_Year { get; set; }

        public DateOnly? Initial_Registration { get; set; }

        public decimal? Purchase_Price { get; set; }
    }
}
