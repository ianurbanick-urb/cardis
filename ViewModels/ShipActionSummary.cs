namespace CARDIS.ViewModels
{
    /// <summary>
    /// What one run of the Vydat button planned and did. The plan (<see cref="Lines"/>,
    /// <see cref="Skipped"/>) is built once by SalesInvoiceHeadersController.BuildShipPlanAsync
    /// and used twice: unchanged, to ask the confirmation the button shows before anything is
    /// posted, and again after <see cref="ShipmentNo"/> is filled in, to say what happened.
    /// </summary>
    public class ShipActionSummary
    {
        /// <summary>"All" or "Selected" - which button was pressed.</summary>
        public string Mode { get; set; } = "";

        /// <summary>Filled in once the plan has actually been posted.</summary>
        public string? ShipmentNo { get; set; }

        public List<ShipActionLine> Lines { get; set; } = new();

        /// <summary>Lines left alone, each with the reason, so nothing goes silently.</summary>
        public List<ShipActionSkip> Skipped { get; set; } = new();

        public decimal TotalQuantity => Lines.Sum(l => l.Quantity);
    }

    public class ShipActionLine
    {
        public int Line_No { get; set; }

        public string? Item_No { get; set; }

        public string? Description { get; set; }

        /// <summary>What the plan asks to ship: min(outstanding, available).</summary>
        public decimal Quantity { get; set; }
    }

    public class ShipActionSkip
    {
        public int Line_No { get; set; }

        public string? Item_No { get; set; }

        public string Reason { get; set; } = "";
    }
}
