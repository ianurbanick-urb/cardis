using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Sales_Invoice_Line")]
    public class SalesInvoiceLine
    {
        [StringLength(50)]
        public string Document_Type { get; set; } = "Invoice";

        [StringLength(20)]
        public string Document_No { get; set; } = "";

        public int Line_No { get; set; }

        public SalesInvoiceHeader? SalesInvoiceHeader { get; set; }

        [StringLength(20)]
        public string? Type { get; set; }

        [StringLength(20)]
        public string? No_ { get; set; }

        [StringLength(20)]
        public string? Location_Code { get; set; }

        [StringLength(100)]
        public string? Description { get; set; }

        [StringLength(10)]
        public string? Unit_of_Measure { get; set; }

        public decimal? Quantity { get; set; }
        public decimal? Unit_Price { get; set; }

        [StringLength(20)]
        public string? Product_Group_Code { get; set; }

        public ProductGroup? ProductGroup { get; set; }

        /// <summary>
        /// The VAT group the line was priced under, copied from the item. Only the percent
        /// was stored before, which left no way to say which setup row produced it.
        /// </summary>
        [StringLength(20)]
        public string? VAT_Prod_Posting_Group { get; set; }

        [StringLength(100)]
        public string? Description_2 { get; set; }

        /// <summary>
        /// Percent knocked off this line, the same field Purchase_Line already carries.
        /// Empty means no discount: Line_Amount is then quantity times price, exactly as
        /// before, so no existing line changes value.
        /// </summary>
        public decimal? Line_Discount_Percent { get; set; }

        public decimal? Line_Amount { get; set; }
        public decimal? VAT_Percent { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        // ------------------------------------------------------------------
        // Shipping and invoicing, in the same meaning Purchase_Line gives them for
        // receiving. One table carries orders and invoices alike: the tracking fields below
        // are kept on the Order rows, the back-references further down on the Invoice rows.
        // ------------------------------------------------------------------

        /// <summary>What the next shipment would take, defaulted to everything outstanding.</summary>
        public decimal? Qty_to_Ship { get; set; }

        public decimal? Quantity_Shipped { get; set; }

        public decimal? Qty_to_Invoice { get; set; }

        public decimal? Quantity_Invoiced { get; set; }

        /// <summary>Shipped but not yet billed - what an invoice drawn from shipments may take.</summary>
        public decimal? Qty_Shipped_Not_Invoiced { get; set; }

        /// <summary>On an invoice line: the shipment line it bills, if it came from one.</summary>
        [StringLength(20)]
        public string? Shipment_No { get; set; }

        public int? Shipment_Line_No { get; set; }

        /// <summary>On an invoice line: the order line behind the shipment.</summary>
        [StringLength(20)]
        public string? Order_No { get; set; }

        public int? Order_Line_No { get; set; }

        /// <summary>
        /// How much of this line is covered by reservations - the sum of the open
        /// Reservation_Entry rows that name it as the demand. Only order lines of type Item
        /// ever carry anything but zero. Always recomputed from those rows, never incremented.
        /// </summary>
        public decimal Reserved_Quantity { get; set; }
    }
}
