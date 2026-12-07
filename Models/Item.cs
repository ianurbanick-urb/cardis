using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Item")]
    public class Item
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(20)]
        public string? Product_Group { get; set; }

        public ProductGroup? ProductGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Group { get; set; }

        public VatGroup? VatGroup { get; set; }

        public decimal? Unit_Cost { get; set; }

        [StringLength(10)]
        public string? Base_Unit_of_Measure { get; set; }

        [StringLength(20)]
        public string? Item_Type { get; set; }

        public bool? Blocked { get; set; }
    }
}
