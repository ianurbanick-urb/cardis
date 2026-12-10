using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// What kind of goods it is, in the widest sense: spare parts, accessories, oils,
    /// tyres. Coarser than the product group, which is what the item is booked under.
    /// </summary>
    [Table("Item_Category")]
    public class ItemCategory
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(100)]
        public string? Description { get; set; }
    }
}
