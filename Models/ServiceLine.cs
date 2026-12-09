using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A line of a service document: a part (Item), work (Labor), an Account or a Comment.
    /// There is no Vehicle type here - the serviced vehicle sits on
    /// <see cref="ServiceHeader.VIN"/>, not on a line.
    /// </summary>
    [Table("Service_Line")]
    public class ServiceLine
    {
        [StringLength(50)]
        public string Document_Type { get; set; } = "Order";

        [StringLength(20)]
        public string Document_No { get; set; } = "";

        public int Line_No { get; set; }

        public ServiceHeader? ServiceHeader { get; set; }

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
