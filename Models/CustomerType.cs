using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Customer_types")]
    public class CustomerType
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(30)]
        public string? TypeOption { get; set; }

        [StringLength(10)]
        public string? GeneralGroupCode { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? VatGroupCode { get; set; }

        public VatGroup? VatGroup { get; set; }
    }
}
