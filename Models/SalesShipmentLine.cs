using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Sales_Shipment_Line")]
    public class SalesShipmentLine
    {
        [StringLength(20)]
        public string Shipment_No { get; set; } = "";

        public int Line_No { get; set; }

        public SalesShipmentHeader? SalesShipmentHeader { get; set; }

        /// <summary>The order line this quantity went out against.</summary>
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

        [StringLength(20)]
        public string? Location_Code { get; set; }

        public Location? Location { get; set; }

        /// <summary>
        /// The FIFO cost this line took out of stock, as a positive amount. The invoice turns
        /// it into COGS pro rata (invoiced / shipped), so the cost of a sale is decided once -
        /// here, when the goods left - and never re-derived from the ledger afterwards.
        /// </summary>
        public decimal Cost_Amount { get; set; }

        /// <summary>
        /// How much of this shipped quantity has already been invoiced. A shipment can be
        /// billed in parts, so what is still open is Quantity - Quantity_Invoiced.
        /// </summary>
        public decimal Quantity_Invoiced { get; set; }
    }
}
