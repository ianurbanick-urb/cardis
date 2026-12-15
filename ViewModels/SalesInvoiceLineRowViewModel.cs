namespace CARDIS.ViewModels
{
    public class SalesInvoiceLineRowViewModel
    {
        public int Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Location_Code { get; set; }
        public string? Description { get; set; }
        public string? Unit_of_Measure { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? Unit_Price { get; set; }
        public string? Product_Group_Code { get; set; }
        public decimal? Line_Amount { get; set; }
        public decimal? VAT_Percent { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        /// <summary>The cached total on the line - every open entry, whatever its supply.</summary>
        public decimal Reserved_Quantity { get; set; }

        /// <summary>
        /// What is promising the outstanding quantity, or null for a line that cannot be
        /// reserved at all (a type other than Item, or no location). Null means the card
        /// draws no label, which is different from drawing "Bez krytí".
        /// </summary>
        public CARDIS.Services.ReservationCoverage? Coverage { get; set; }

        /// <summary>The label for <see cref="Coverage"/>, worked out on the server.</summary>
        public CARDIS.Services.CoverageBadge? Coverage_Badge { get; set; }

        /// <summary>Whether a reserve or cancel action would consider this line.</summary>
        public bool Reservable => Coverage != null;
    }
}
