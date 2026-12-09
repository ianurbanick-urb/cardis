using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A posted goods receipt: what physically arrived from the vendor, archived and never
    /// edited afterwards. The stock movement (Item_Ledger_Entry) happens here; the GL is only
    /// touched later, by the vendor's invoice.
    /// </summary>
    [Table("Purchase_Receipt_Header")]
    public class PurchaseReceiptHeader
    {
        [Key]
        [StringLength(20)]
        public string Receipt_No { get; set; } = "";

        public DateOnly? Posting_Date { get; set; }

        [StringLength(20)]
        public string? Buy_from_Vendor_No { get; set; }

        public Vendor? BuyFromVendor { get; set; }

        [StringLength(20)]
        public string? Order_No { get; set; }

        /// <summary>The vendor's own delivery-note number.</summary>
        [StringLength(35)]
        public string? Vendor_Shipment_No { get; set; }

        [StringLength(20)]
        public string? Location_Code { get; set; }

        public Location? Location { get; set; }

        public DateTime Posted_At { get; set; } = DateTime.Now;

        [StringLength(50)]
        public string? Posted_By { get; set; }

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }
    }
}
