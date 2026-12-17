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

        /// <summary>The VAT group the line was priced under - shown in the row's detail.</summary>
        public string? VAT_Prod_Posting_Group { get; set; }

        /// <summary>Percent off; empty means none and the amount is quantity times price.</summary>
        public decimal? Line_Discount_Percent { get; set; }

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

        /// <summary>What has already gone out and been billed - a row that has may not be cut.</summary>
        public decimal? Quantity_Shipped { get; set; }
        public decimal? Quantity_Invoiced { get; set; }

        /// <summary>
        /// Why this row's figures are fixed, or null when they may still be changed. A row
        /// that has shipped or been billed is history; the card says so in the row rather
        /// than letting the user type into a box the server would refuse.
        /// </summary>
        public string? Frozen_Reason =>
            (Quantity_Shipped ?? 0m) > 0m ? $"Vydáno {Quantity_Shipped:0.##} - řádek už nelze měnit."
            : (Quantity_Invoiced ?? 0m) > 0m ? $"Vyfakturováno {Quantity_Invoiced:0.##} - řádek už nelze měnit."
            : null;
    }
}
