using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>Whose price a catalogue price row carries: LIST, DEALER.</summary>
    [Table("Item_Price_Category")]
    public class ItemPriceCategory
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }
    }
}
