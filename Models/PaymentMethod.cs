using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Payment_method")]
    public class PaymentMethod
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }
    }
}
