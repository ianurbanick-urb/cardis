using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One price of one catalogue part, in one category, valid from a date. A price change
    /// is a new row rather than an overwrite, so what a part cost last year is still
    /// readable; Valid_To_Date empty means the row is the one in force from its start date
    /// onwards.
    /// </summary>
    [Table("Item_Master_Price")]
    public class ItemMasterPrice
    {
        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        [StringLength(20)]
        public string Item_No { get; set; } = "";

        [StringLength(10)]
        public string Item_Price_Category { get; set; } = "";

        public DateOnly Valid_From_Date { get; set; }

        public DateOnly? Valid_To_Date { get; set; }

        public decimal Price { get; set; }

        /// <summary>
        /// How many units the price covers - a manufacturer quotes some parts per hundred
        /// (clips, washers), so the unit price is Price / this.
        /// </summary>
        public decimal Qty_per_Price_Indication { get; set; } = 1;
    }
}
