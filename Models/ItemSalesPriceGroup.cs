using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// Which price band a customer is in. The band is named on the customer and read by
    /// the sales price rules, so "VIP pays less" is a row in a table rather than a
    /// condition somewhere in code.
    /// </summary>
    [Table("Item_Sales_Price_Group")]
    public class ItemSalesPriceGroup
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }
    }
}
