using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One rule for turning the manufacturer's catalogue price into a price on the item
    /// card. Which card field it fills is <see cref="Item_Price_Base"/>; which catalogue
    /// price it starts from is <see cref="Item_Price_Category"/>.
    ///
    /// Rules form bands: several rows differing only in <see cref="From_Old_Price"/> let a
    /// cheap part carry a bigger surcharge than an expensive one. The row that applies is
    /// the highest From_Old_Price still at or below the catalogue price.
    ///
    /// An empty <see cref="Item_Group"/> means every group of the make. That is the
    /// table's own convention, and it keeps a blanket rule down to one row.
    /// </summary>
    [Table("Item_File_Price_Calc")]
    public class ItemFilePriceCalc
    {
        /// <summary>Which field on the item card this fills: Unit Price, Unit Cost or List Price.</summary>
        [StringLength(20)]
        public string Item_Price_Base { get; set; } = "";

        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        [StringLength(10)]
        public string Item_Group { get; set; } = "";

        public decimal From_Old_Price { get; set; }

        public DateOnly Valid_From_Date { get; set; }

        /// <summary>Which catalogue price the calculation starts from.</summary>
        [StringLength(10)]
        public string Item_Price_Category { get; set; } = "";

        /// <summary>Surcharge adds the percentage, Reduction takes it off.</summary>
        [StringLength(10)]
        public string Calculation_Type { get; set; } = "";

        public decimal Factor_Percent { get; set; }

        /// <summary>The fields an item card carries a calculated price in.</summary>
        public static readonly string[] PriceBases = { "Unit Price", "Unit Cost", "List Price" };

        public static readonly string[] CalculationTypes = { "Surcharge", "Reduction" };
    }
}
