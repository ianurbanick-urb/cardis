using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Purchase_Receipt_Line")]
    public class PurchaseReceiptLine
    {
        [StringLength(20)]
        public string Receipt_No { get; set; } = "";

        public int Line_No { get; set; }

        public PurchaseReceiptHeader? PurchaseReceiptHeader { get; set; }

        /// <summary>The order line this quantity was received against.</summary>
        [StringLength(20)]
        public string? Order_No { get; set; }

        public int? Order_Line_No { get; set; }

        [StringLength(20)]
        public string? Type { get; set; }

        [StringLength(20)]
        public string? No_ { get; set; }

        [StringLength(100)]
        public string? Description { get; set; }

        [StringLength(10)]
        public string? Unit_of_Measure { get; set; }

        public decimal? Quantity { get; set; }
        public decimal? Direct_Unit_Cost { get; set; }

        [StringLength(20)]
        public string? Location_Code { get; set; }

        public Location? Location { get; set; }

        /// <summary>
        /// How much of this received quantity the vendor has already invoiced. A receipt can
        /// be billed in parts, so what is still open is Quantity - Quantity_Invoiced.
        /// </summary>
        public decimal Quantity_Invoiced { get; set; }
    }
}
