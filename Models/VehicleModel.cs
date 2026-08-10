using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Model")]
    public class VehicleModel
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

        [StringLength(20)]
        public string? Make { get; set; }

        public Make? MakeLookup { get; set; }
    }
}
