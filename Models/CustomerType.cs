using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Customer_types")]
    public class CustomerType
    {
        [Key]
        [StringLength(10)]
        public string code { get; set; } = "";

        [StringLength(50)]
        public string? description { get; set; }

        [StringLength(30)]
        public string? type_option { get; set; }

        [StringLength(10)]
        public string? gen_group_code { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? vat_group_code { get; set; }

        public VatGroup? VatGroup { get; set; }
    }
}
