using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class VehicleSaleViewModel
    {
        [Required]
        public string Customer_No { get; set; } = "";

        [Required]
        public string VIN { get; set; } = "";

        public decimal? Unit_Price { get; set; }
        public DateOnly? Posting_Date { get; set; }
    }
}
