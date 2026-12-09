namespace CARDIS.ViewModels
{
    public class SetupHubViewModel
    {
        public List<SetupAreaViewModel> Areas { get; set; } = new();

        public int TileCount => Areas.Sum(area => area.Tiles.Count);
    }

    public class SetupAreaViewModel
    {
        public string Area { get; set; } = "";
        public List<SetupTileViewModel> Tiles { get; set; } = new();
    }

    public class SetupTileViewModel
    {
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Description { get; set; }
        public string Controller { get; set; } = "";
        public string Action { get; set; } = "";
    }
}
