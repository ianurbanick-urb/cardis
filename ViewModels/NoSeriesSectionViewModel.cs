namespace CARDIS.ViewModels
{
    public class NoSeriesSectionViewModel
    {
        public string Section { get; set; } = "";
        public List<NoSeriesRowViewModel> Rows { get; set; } = new();
    }

    /// <summary>One branch-and-location pair the number series can be set up for.</summary>
    public class NoSeriesPlaceViewModel
    {
        public string BranchCode { get; set; } = "";
        public string LocationCode { get; set; } = "";
    }
}
