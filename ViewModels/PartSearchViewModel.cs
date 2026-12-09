namespace CARDIS.ViewModels
{
    public class PartSearchViewModel
    {
        public string? Query { get; set; }
        public List<PartSearchRowViewModel> Results { get; set; } = new();

        /// <summary>Documents whose number matches the search term (the global search lands here).</summary>
        public List<PartSearchDocumentViewModel> Documents { get; set; } = new();
    }

    public class PartSearchRowViewModel
    {
        public string Code { get; set; } = "";
        public string? Description { get; set; }
        public string? Product_Group { get; set; }
        public string? Unit_of_Measure { get; set; }
        public string? Item_Type { get; set; }
        public bool Blocked { get; set; }

        public List<PartStockViewModel> Stock { get; set; } = new();

        public decimal TotalStock => Stock.Sum(s => s.Quantity);

        public decimal OnOrderQuantity { get; set; }
        public DateOnly? NextExpectedDate { get; set; }
    }

    public class PartStockViewModel
    {
        public string Location_Code { get; set; } = "";
        public decimal Quantity { get; set; }

        /// <summary>
        /// True when the user may work at this location. Stock of the whole branch is shown
        /// for information; only these locations can be received into or shipped from.
        /// </summary>
        public bool IsUserLocation { get; set; }
    }

    public class PartSearchDocumentViewModel
    {
        public string Kind { get; set; } = "";
        public string? DocumentType { get; set; }
        public string No { get; set; } = "";
        public string? Description { get; set; }
        public string Url { get; set; } = "";
    }
}
