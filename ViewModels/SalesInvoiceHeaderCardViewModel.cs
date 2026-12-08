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
        public string? Customer_No { get; set; }
        public string? General_Group_Code { get; set; }
        public string? VAT_Group_Code { get; set; }
        public string? Currency_Code { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
        public string? Status { get; set; }

        public List<SalesInvoiceLineRowViewModel> Lines { get; set; } = new();
    }
}
