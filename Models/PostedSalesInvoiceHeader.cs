using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Posted_Sales_Invoice_Header")]
    public class PostedSalesInvoiceHeader
    {
        [Key]
        [StringLength(20)]
        public string Document_No { get; set; } = "";

        [StringLength(50)]
        public string Document_Type { get; set; } = "Invoice";

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }

        [StringLength(20)]
        public string? Customer_No { get; set; }

        /// <summary>Carried over from the document, not re-read from the customer card.</summary>
        [StringLength(20)]
        public string? Customer_Posting_Group { get; set; }

        [StringLength(20)]
        public string? Salesperson_Code { get; set; }

        [StringLength(20)]
        public string? Bill_to_Customer_No { get; set; }

        [StringLength(100)]
        public string? Bill_to_Customer_Name { get; set; }

        /// <summary>
        /// The contact the document was written against. A snapshot, like the name and the
        /// address: the customer's card moves on, the document keeps the number that was
        /// called and the address the invoice was sent to.
        /// </summary>
        [StringLength(30)]
        public string? Phone_No { get; set; }

        [StringLength(100)]
        public string? E_Mail { get; set; }

        [StringLength(10)]
        public string? General_Group_Code { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Group_Code { get; set; }

        public VatGroup? VatGroup { get; set; }

        [StringLength(10)]
        public string? Currency_Code { get; set; }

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

        /// <summary>The price band the document was priced in - carried over, not re-read from the payer.</summary>
        [StringLength(10)]
        public string? Item_Sales_Price_Group { get; set; }
    }
}

