using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Product_group")]
    public class ProductGroup
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(10)]
        public string? VAT_Group { get; set; }

        public VatGroup? VatGroup { get; set; }
    }
}
