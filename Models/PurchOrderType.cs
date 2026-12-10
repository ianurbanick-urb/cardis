using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// Why the order was placed - replenishing stock, or a rush order for a customer
    /// waiting at the counter. A price rule may charge the two differently.
    /// </summary>
    [Table("Purch_Order_Type")]
    public class PurchOrderType
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }
    }
}
