using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class SalesInvoiceHeaderCardViewModel
    {
        public string? OriginalDocumentType { get; set; }
        public string? OriginalNo { get; set; }

        [Required]
        public string Document_Type { get; set; } = "";

        [Required]
        public string Document_No { get; set; } = "";

        public string? Order_No { get; set; }
        public string? Quote_No { get; set; }

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }
        public DateOnly? Promised_Delivery_Date { get; set; }

        public string? Customer_No { get; set; }
        public string? Sell_to_Customer_Name { get; set; }

        public string? General_Group_Code { get; set; }
        public string? VAT_Group_Code { get; set; }
        public string? Currency_Code { get; set; }
        public string? Payment_Terms_Code { get; set; }
        public string? Payment_Method_Code { get; set; }

        /// <summary>Copied from the customer when they are picked; posting reads it here.</summary>
        public string? Customer_Posting_Group { get; set; }

        public string? Salesperson_Code { get; set; }

        /// <summary>Why the document exists; a price rule may charge the types differently.</summary>
        public string? Purch_Order_Type { get; set; }
        /// <summary>Where the document belongs; shown on the card, never edited there.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        public string? Location_Code { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
        public string? Status { get; set; }

        public List<SalesInvoiceLineRowViewModel> Lines { get; set; } = new();
    }
}
