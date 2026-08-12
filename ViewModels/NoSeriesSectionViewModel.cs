namespace CARDIS.ViewModels
{
    public class NoSeriesSectionViewModel
    {
        public string Section { get; set; } = "";
        public List<NoSeriesRowViewModel> Rows { get; set; } = new();
    }
}
