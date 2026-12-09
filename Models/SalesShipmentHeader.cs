using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A posted goods shipment: what physically left for the customer, archived and never
    /// edited afterwards. The stock movement (Item_Ledger_Entry) happens here; the GL is only
    /// touched later, by the customer's invoice.
    ///
    /// The mirror image of <see cref="PurchaseReceiptHeader"/>.
    /// </summary>
    [Table("Sales_Shipment_Header")]
    public class SalesShipmentHeader
    {
        [Key]
        [StringLength(20)]
        public string Shipment_No { get; set; } = "";

        public DateOnly? Posting_Date { get; set; }

        [StringLength(20)]
        public string? Sell_to_Customer_No { get; set; }

        [StringLength(20)]
        public string? Order_No { get; set; }

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        [StringLength(20)]
        public string? Location_Code { get; set; }

        public Location? Location { get; set; }

        public DateTime Posted_At { get; set; } = DateTime.Now;

        [StringLength(50)]
        public string? Posted_By { get; set; }
    }
}
