using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Posted_Service_Line")]
    public class PostedServiceLine
    {
        [StringLength(20)]
        public string Document_No { get; set; } = "";

        public int Line_No { get; set; }

        public PostedServiceHeader? PostedServiceHeader { get; set; }

        [StringLength(20)]
        public string? Type { get; set; }

        [StringLength(20)]
        public string? No_ { get; set; }

        [StringLength(100)]
        public string? Description { get; set; }

        [StringLength(10)]
        public string? Unit_of_Measure { get; set; }

        [StringLength(10)]
        public string? Location_Code { get; set; }

        public decimal? Quantity { get; set; }
        public decimal? Unit_Price { get; set; }

        [StringLength(20)]
        public string? Product_Group_Code { get; set; }

        public ProductGroup? ProductGroup { get; set; }

        public decimal? Line_Amount { get; set; }
        public decimal? VAT_Percent { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
    }
}
