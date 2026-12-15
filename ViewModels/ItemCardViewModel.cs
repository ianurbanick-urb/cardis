using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    /// <summary>One row of the stock item list.</summary>
    public class ItemListRowViewModel
    {
        public string Code { get; set; } = "";
        public string? Description { get; set; }
        public string? Make_Code { get; set; }
        public string? Item_Group { get; set; }
        public string? Base_Unit_of_Measure { get; set; }
        public decimal? Unit_Price { get; set; }
        public decimal? Unit_Cost { get; set; }
        public decimal? List_Price { get; set; }
        public bool? Blocked { get; set; }
    }

    public class ItemListViewModel
    {
        public List<ItemListRowViewModel> Rows { get; set; } = new();
        public string? Make { get; set; }
        public string? Search { get; set; }
        public int Page { get; set; } = 1;
        public bool HasNextPage { get; set; }
    }

    /// <summary>The stock item card: what the part is, and what it is priced at.</summary>
    public class ItemCardViewModel
    {
        public bool IsNew { get; set; }

        /// <summary>The code as it was opened, so a rename still finds the row to update.</summary>
        public string? OriginalCode { get; set; }

        [Required(ErrorMessage = "Číslo zboží je povinné.")]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(20)]
        public string? Make_Code { get; set; }

        [StringLength(10)]
        public string? Item_Group { get; set; }

        [StringLength(20)]
        public string? Product_Group { get; set; }

        [StringLength(10)]
        public string? VAT_Group { get; set; }

        [StringLength(10)]
        public string? Base_Unit_of_Measure { get; set; }

        [StringLength(20)]
        public string? Item_Type { get; set; }

        /// <summary>Who this part is usually bought from.</summary>
        [StringLength(20)]
        public string? Vendor_No { get; set; }

        public bool Blocked { get; set; }

        public decimal? Unit_Price { get; set; }

        public decimal? Unit_Cost { get; set; }

        public decimal? List_Price { get; set; }

        /// <summary>
        /// What the manufacturer's price list says today, per category - shown beside the
        /// prices so it is clear what a recalculation would start from.
        /// </summary>
        public List<ItemCatalogPriceViewModel> CatalogPrices { get; set; } = new();
    }

    public class ItemCatalogPriceViewModel
    {
        public string Item_Price_Category { get; set; } = "";
        public decimal Unit_Price { get; set; }
        public DateOnly Valid_From_Date { get; set; }
        public DateOnly? Valid_To_Date { get; set; }
    }
}
