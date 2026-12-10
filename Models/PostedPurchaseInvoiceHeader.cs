using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Posted_Purchase_Invoice_Header")]
    public class PostedPurchaseInvoiceHeader
    {
        [Key]
        [StringLength(20)]
        public string Document_No { get; set; } = "";

        [StringLength(50)]
        public string Document_Type { get; set; } = "Invoice";

        [StringLength(20)]
        public string? Buy_from_Vendor_No { get; set; }

        public Vendor? BuyFromVendor { get; set; }

        [StringLength(20)]
        public string? Pay_to_Vendor_No { get; set; }

        /// <summary>Carried over from the document, not re-read from the vendor card.</summary>
        [StringLength(20)]
        public string? Vendor_Posting_Group { get; set; }

        public Vendor? PayToVendor { get; set; }

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }

        [StringLength(20)]
        public string? Vendor_Invoice_No { get; set; }

        [StringLength(10)]
        public string? Currency_Code { get; set; }

        [StringLength(10)]
        public string? General_Group_Code { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Group_Code { get; set; }

        public VatGroup? VatGroup { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        public DateTime Posted_At { get; set; } = DateTime.Now;

        [StringLength(50)]
        public string? Posted_By { get; set; }

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        /// <summary>The location the document was made at; the number series follows it.</summary>
        [StringLength(40)]
        public string? Location_Code { get; set; }

        /// <summary>
        /// Why the document exists - stock replenishment, a rush order. A price rule may
        /// read it, so the document keeps the type it was priced under.
        /// </summary>
        [StringLength(10)]
        public string? Purch_Order_Type { get; set; }
    }
}

