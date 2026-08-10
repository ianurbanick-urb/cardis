using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Payment_term")]
    public class PaymentTerm
    {
        [Key]
        [StringLength(10)]
        public string code { get; set; } = "";

        [StringLength(50)]
        public string? description { get; set; }
    }
}
