using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One rule for the price a document line gets. It reads a price off the item card -
    /// or, when <see cref="Item_Price_Category"/> is filled, straight out of the
    /// manufacturer's catalogue - and adjusts it for who is buying.
    ///
    /// Three of the columns select who the rule is for: the customer's price group, the
    /// order type and the group of parts. Each may be empty, which means "all of them", so
    /// one rule can cover everybody and a more specific one can sit beside it. The rule
    /// that wins is the one matching on the most of those three.
    /// </summary>
    [Table("Item_Sales_Price_Calc")]
    public class ItemSalesPriceCalc
    {
        [StringLength(10)]
        public string Item_Sales_Price_Group { get; set; } = "";

        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        [StringLength(10)]
        public string Purch_Order_Type { get; set; } = "";

        [StringLength(10)]
        public string Item_Group { get; set; } = "";

        public decimal From_Sales_Price { get; set; }

        public DateOnly Valid_From_Date { get; set; }

        /// <summary>Which field on the document line the rule prices: Unit Price or Unit Cost.</summary>
        [StringLength(20)]
        public string Price_Selection { get; set; } = "";

        /// <summary>Which price the calculation starts from.</summary>
        [StringLength(20)]
        public string Item_Price_Base { get; set; } = "";

        public decimal Surcharge_Percent { get; set; }

        public decimal Discount_Percent { get; set; }

        public DateOnly? Valid_To_Date { get; set; }

        /// <summary>
        /// Set to take the starting price out of the manufacturer's catalogue in this
        /// category instead of off the item card.
        /// </summary>
        [StringLength(10)]
        public string? Item_Price_Category { get; set; }

        /// <summary>The line fields a rule can price.</summary>
        public static readonly string[] PriceSelections = { "Unit Price", "Unit Cost", "List Price" };

        /// <summary>What the calculation starts from.</summary>
        public static readonly string[] PriceBases =
        {
            "Sales Price", "Purchase Price", "List Price",
            "Unit Cost (avg.)", "Unit Cost (fixed)", "Unit Cost"
        };
    }
}
