using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Posted_Purchase_Invoice_Line")]
    public class PostedPurchaseInvoiceLine
    {
        [StringLength(20)]
        public string Document_No { get; set; } = "";

        public int Line_No { get; set; }

        public PostedPurchaseInvoiceHeader? PostedPurchaseInvoiceHeader { get; set; }

        [StringLength(20)]
        public string? Type { get; set; }

        [StringLength(20)]
        public string? No_ { get; set; }

        [StringLength(100)]
        public string? Description { get; set; }

        public decimal? Quantity { get; set; }
        public decimal? Direct_Unit_Cost { get; set; }

        [StringLength(20)]
        public string? Product_Group_Code { get; set; }

        public ProductGroup? ProductGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Prod_Posting_Group { get; set; }

        public VatGroup? VatProdPostingGroup { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
        public decimal? VAT_Percent { get; set; }

        /// <summary>Which receipt line this invoiced quantity came from, when invoiced from a receipt.</summary>
        [StringLength(20)]
        public string? Receipt_No { get; set; }

        public int? Receipt_Line_No { get; set; }

        /// <summary>
        /// How much of this line's amount was a price difference against the receipt rather
        /// than the cost of the goods. Kept so that a stock value and an invoice that do not
        /// match can be explained years later.
        /// </summary>
        public decimal Cost_Adjustment_Amount { get; set; }

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        /// <summary>The location the document was made at; the number series follows it.</summary>
        [StringLength(40)]
        public string? Location_Code { get; set; }
    }
}
