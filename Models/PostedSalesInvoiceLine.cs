using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Posted_Sales_Invoice_Line")]
    public class PostedSalesInvoiceLine
    {
        [StringLength(20)]
        public string Document_No { get; set; } = "";

        public int Line_No { get; set; }

        public PostedSalesInvoiceHeader? PostedSalesInvoiceHeader { get; set; }

        [StringLength(20)]
        public string? Type { get; set; }

        [StringLength(20)]
        public string? No_ { get; set; }

        [StringLength(100)]
        public string? Description { get; set; }

        /// <summary>The VAT group the line was priced under, as the document recorded it.</summary>
        [StringLength(20)]
        public string? VAT_Prod_Posting_Group { get; set; }

        public decimal? Quantity { get; set; }
        public decimal? Unit_Price { get; set; }

        [StringLength(20)]
        public string? Product_Group_Code { get; set; }

        public ProductGroup? ProductGroup { get; set; }

        /// <summary>Copied from the draft line, so the amount can be explained afterwards.</summary>
        public decimal? Line_Discount_Percent { get; set; }

        public decimal? Line_Amount { get; set; }
        public decimal? VAT_Percent { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        /// <summary>Which shipment line this invoiced line billed, when it came from one.</summary>
        [StringLength(20)]
        public string? Shipment_No { get; set; }

        public int? Shipment_Line_No { get; set; }

        [StringLength(20)]
        public string? Order_No { get; set; }

        public int? Order_Line_No { get; set; }
    }
}
