using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Purchase_Header")]
    public class PurchaseHeader
    {
        [StringLength(50)]
        public string Document_Type { get; set; } = "";

        [StringLength(20)]
        public string No_ { get; set; } = "";

        [StringLength(20)]
        public string? Buy_from_Vendor_No { get; set; }

        public Vendor? BuyFromVendor { get; set; }

        [StringLength(100)]
        public string? Buy_from_Vendor_Name { get; set; }

        [StringLength(20)]
        public string? Pay_to_Vendor_No { get; set; }

        public Vendor? PayToVendor { get; set; }

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }

        /// <summary>When the goods are due; seeded onto every line created on this document.</summary>
        public DateOnly? Expected_Receipt_Date { get; set; }

        [StringLength(35)]
        public string? Vendor_Invoice_No { get; set; }

        [StringLength(10)]
        public string? Currency_Code { get; set; }

        [StringLength(10)]
        public string? Payment_Terms_Code { get; set; }

        public PaymentTerm? PaymentTerm { get; set; }

        [StringLength(10)]
        public string? Payment_Method_Code { get; set; }

        public PaymentMethod? PaymentMethod { get; set; }

        [StringLength(20)]
        public string? Location_Code { get; set; }

        public Location? Location { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        [StringLength(50)]
        public string? Status { get; set; }

        /// <summary>
        /// Which payables account this document posts to, copied from the vendor when they
        /// were picked - the purchase counterpart of Customer_Posting_Group.
        /// </summary>
        [StringLength(20)]
        public string? Vendor_Posting_Group { get; set; }

        [StringLength(20)]
        public string? Order_No { get; set; }

        [StringLength(20)]
        public string? Quote_No { get; set; }

        [StringLength(10)]
        public string? General_Group_Code { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Group_Code { get; set; }

        public VatGroup? VatGroup { get; set; }

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        /// <summary>
        /// Why the document exists - stock replenishment, a rush order. A price rule may
        /// read it, so the document keeps the type it was priced under.
        /// </summary>
        [StringLength(10)]
        public string? Purch_Order_Type { get; set; }
    }
}

