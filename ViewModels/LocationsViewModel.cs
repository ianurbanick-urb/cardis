namespace CARDIS.ViewModels
{
    /// <summary>Setup → Sklad → Lokace: the locations and the worksheets they feed.</summary>
    public class LocationsViewModel
    {
        public bool CanEdit { get; set; }

        public List<LocationRowViewModel> Rows { get; set; } = new();
    }

    public class LocationRowViewModel
    {
        public string Code { get; set; } = "";

        public string Description { get; set; } = "";

        /// <summary>What is actually stored - empty means the convention.</summary>
        public string? Worksheet_Code_Stock { get; set; }

        public string? Worksheet_Code_Urgent { get; set; }

        /// <summary>What a reservation would use, convention included.</summary>
        public string Effective_Stock { get; set; } = "";

        public string Effective_Urgent { get; set; } = "";

        /// <summary>
        /// Whether that worksheet is there yet. A "no" is normal rather than wrong: the
        /// worksheet is created the first time something lands in it.
        /// </summary>
        public bool Stock_Exists { get; set; }

        public bool Urgent_Exists { get; set; }

        public List<LocationWorksheetChoice> Choices { get; set; } = new();
    }

    public class LocationWorksheetChoice
    {
        public string Code { get; set; } = "";

        public string? Description { get; set; }

        public string? Default_Order_Type { get; set; }

        public int Line_Count { get; set; }
    }
}
