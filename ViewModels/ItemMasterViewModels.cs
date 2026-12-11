using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    /// <summary>
    /// One page of the catalogue list. The catalogue is expected to hold hundreds of
    /// thousands of rows, so the page never learns how many there are in total: it asks
    /// for one row more than it shows and reads "there is a next page" off that, which
    /// costs a seek instead of a scan of the whole table.
    /// </summary>
    public class ItemMasterListViewModel
    {
        public string? Make { get; set; }
        public string? Search { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public bool HasNextPage { get; set; }
        public bool HasPreviousPage => Page > 1;

        public List<ItemMasterListRowViewModel> Rows { get; set; } = new();
    }

    public class ItemMasterListRowViewModel
    {
        public string Make_Code { get; set; } = "";
        public string No_ { get; set; } = "";
        public string? Description { get; set; }
        public string? Search_Description { get; set; }
        public string? Product_Group { get; set; }
        public string? Base_Unit_of_Measure { get; set; }
        public bool Blocked { get; set; }

        /// <summary>True when this catalogue part is already in the dealer's stock list.</summary>
        public bool IsStocked { get; set; }

        /// <summary>
        /// Set when the number is stocked under a different make. The part cannot be
        /// created, because the Item table is keyed by number alone.
        /// </summary>
        public string? StockedUnderMake { get; set; }
    }

    /// <summary>One line of the summary after creating a batch of items.</summary>
    public class ItemMasterCreateRowViewModel
    {
        public string Make_Code { get; set; } = "";
        public string No_ { get; set; } = "";

        /// <summary>Založeno / Už existuje / Chyba.</summary>
        public string Outcome { get; set; } = "";

        public string? Detail { get; set; }

        public bool IsError { get; set; }
    }

    /// <summary>The catalogue card: the part's own fields plus its whole price list.</summary>
    public class ItemMasterCardViewModel
    {
        /// <summary>Empty on a new part; the key cannot be edited once it is saved.</summary>
        public string? OriginalMakeCode { get; set; }
        public string? OriginalNo { get; set; }

        public bool IsNew => string.IsNullOrEmpty(OriginalNo);

        [Required(ErrorMessage = "Značka je povinná.")]
        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        [Required(ErrorMessage = "Číslo dílu je povinné.")]
        [StringLength(20)]
        public string No_ { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(50)]
        public string? Description_2 { get; set; }

        [StringLength(50)]
        public string? Search_Description { get; set; }

        [StringLength(10)]
        public string? Base_Unit_of_Measure { get; set; }

        [StringLength(10)]
        public string? Item_Group { get; set; }

        [StringLength(20)]
        public string? Product_Group { get; set; }

        [StringLength(20)]
        public string? VAT_Group { get; set; }

        [StringLength(20)]
        public string? Replaced_No { get; set; }

        [StringLength(20)]
        public string? Alternative_No { get; set; }

        public decimal? Minimum_Quantity { get; set; }
        public decimal? Weight { get; set; }
        public decimal? Gross_Weight { get; set; }

        [StringLength(80)]
        public string? Vehicle_Type { get; set; }

        [StringLength(20)]
        public string? Vendor_No { get; set; }

        public bool Blocked { get; set; }

        public DateOnly? Last_Date_Modified { get; set; }

        /// <summary>The whole price list of this part, newest validity first.</summary>
        public List<ItemMasterPriceRowViewModel> Prices { get; set; } = new();

        /// <summary>What the part costs today, one line per category.</summary>
        public List<ItemMasterCurrentPriceViewModel> CurrentPrices { get; set; } = new();
    }

    public class ItemMasterPriceRowViewModel
    {
        public string Item_Price_Category { get; set; } = "";
        public string? Category_Description { get; set; }
        public DateOnly Valid_From_Date { get; set; }
        public DateOnly? Valid_To_Date { get; set; }
        public decimal Price { get; set; }
        public decimal Qty_per_Price_Indication { get; set; } = 1;

        /// <summary>True when today falls inside this row's validity.</summary>
        public bool IsCurrent { get; set; }
    }

    public class ItemMasterCurrentPriceViewModel
    {
        public string Item_Price_Category { get; set; } = "";
        public string? Category_Description { get; set; }
        public decimal Price { get; set; }
        public decimal Qty_per_Price_Indication { get; set; } = 1;

        /// <summary>Price for a single unit, which is what a quote needs.</summary>
        public decimal UnitPrice => Qty_per_Price_Indication == 0
            ? Price
            : Math.Round(Price / Qty_per_Price_Indication, 2);

        public DateOnly Valid_From_Date { get; set; }
        public DateOnly? Valid_To_Date { get; set; }
    }
}
