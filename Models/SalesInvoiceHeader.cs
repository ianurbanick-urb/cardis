using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Sales_Invoice_Header")]
    public class SalesInvoiceHeader
    {
        [StringLength(50)]
        public string Document_Type { get; set; } = "Invoice";

        [StringLength(20)]
        public string Document_No { get; set; } = "";

        [StringLength(20)]
        public string? Order_No { get; set; }

        [StringLength(20)]
        public string? Quote_No { get; set; }

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }

        /// <summary>When the customer was promised the goods - what the order is late against.</summary>
        public DateOnly? Promised_Delivery_Date { get; set; }

        [StringLength(20)]
        public string? Customer_No { get; set; }

        public Customer? Customer { get; set; }

        [StringLength(100)]
        public string? Sell_to_Customer_Name { get; set; }

        [StringLength(10)]
        public string? General_Group_Code { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Group_Code { get; set; }

        public VatGroup? VatGroup { get; set; }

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

        /// <summary>
        /// Which receivables account this document posts to, copied from the customer when
        /// they were picked. Posting reads it here rather than from the customer card, so a
        /// customer moved to another group next year does not rewrite what this posted.
        /// </summary>
        [StringLength(20)]
        public string? Customer_Posting_Group { get; set; }

        [StringLength(20)]
        public string? Salesperson_Code { get; set; }

        /// <summary>The sell-to address as it stood when the document was written.</summary>
        public int? Sell_to_Address_ID { get; set; }

        /// <summary>Who is invoiced. Ordinarily the same as sell-to.</summary>
        [StringLength(20)]
        public string? Bill_to_Customer_No { get; set; }

        [StringLength(100)]
        public string? Bill_to_Customer_Name { get; set; }

        public int? Bill_to_Address_ID { get; set; }

        /// <summary>
        /// The contact the document was written against. A snapshot, like the name and the
        /// address: the customer's card moves on, the document keeps the number that was
        /// called and the address the invoice was sent to.
        /// </summary>
        [StringLength(30)]
        public string? Phone_No { get; set; }

        [StringLength(100)]
        public string? E_Mail { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        [StringLength(20)]
        public string Status { get; set; } = "Draft";

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        /// <summary>
        /// Why the document exists - stock replenishment, a rush order. A price rule may
        /// read it, so the document keeps the type it was priced under.
        /// </summary>
        [StringLength(10)]
        public string? Purch_Order_Type { get; set; }

        /// <summary>
        /// The price band this document is priced in - the payer's, not necessarily the
        /// sell-to customer's. Stored rather than re-read each time, for the same reason
        /// Purch_Order_Type is: a price rule changed later should not reprice what already
        /// posted, and the payer moving to another band should not retouch an open document
        /// nobody has re-saved since. Refreshed whenever the customer or the payer changes.
        /// </summary>
        [StringLength(10)]
        public string? Item_Sales_Price_Group { get; set; }
    }
}

