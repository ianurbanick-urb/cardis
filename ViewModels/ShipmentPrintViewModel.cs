using CARDIS.Services;

namespace CARDIS.ViewModels
{
    /// <summary>
    /// Everything Views/SalesShipments/Print.cshtml needs, read once in the controller so the
    /// view itself stays free of queries - the same document is meant to be handed later to a
    /// PDF renderer that only sees the finished HTML, never the database.
    /// </summary>
    public class ShipmentPrintViewModel
    {
        public string ShipmentNo { get; set; } = "";
        public DateOnly? PostingDate { get; set; }
        public string? OrderNo { get; set; }

        /// <summary>
        /// The header's left-hand side - ICompanyInfoService.GetForPrintAsync(), shared with
        /// whichever print page comes next. A shipment never shows the bank fields on it;
        /// see Print.cshtml for where that line is drawn.
        /// </summary>
        public CompanyPrintInfo Company { get; set; } = new();

        public string? BranchDisplay { get; set; }
        public string? LocationDisplay { get; set; }

        public string? CustomerName { get; set; }
        public string? CustomerRegistrationNo { get; set; }
        public string? CustomerVatRegistrationNo { get; set; }
        public IReadOnlyList<string> CustomerAddressLines { get; set; } = Array.Empty<string>();

        /// <summary>Empty when the order carried no delivery address of its own - the card omits the box.</summary>
        public IReadOnlyList<string> DeliveryAddressLines { get; set; } = Array.Empty<string>();

        /// <summary>Text of the order's own Comment lines, if it had any.</summary>
        public string? Note { get; set; }

        public string? IssuedBy { get; set; }
        public DateTime IssuedAt { get; set; }

        public List<ShipmentPrintLine> Lines { get; set; } = new();

        public decimal TotalQuantity => Lines.Sum(l => l.Quantity ?? 0m);
    }

    public class ShipmentPrintLine
    {
        public int LineNo { get; set; }
        public string? ItemNo { get; set; }
        public string? Description { get; set; }
        public string? UnitOfMeasure { get; set; }
        public decimal? Quantity { get; set; }
    }
}
