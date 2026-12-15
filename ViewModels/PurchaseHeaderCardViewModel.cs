using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class PurchaseHeaderCardViewModel
    {
        public string? OriginalDocumentType { get; set; }
        public string? OriginalNo { get; set; }

        [Required]
        public string Document_Type { get; set; } = "";

        public string? No_ { get; set; }

        public string? Buy_from_Vendor_No { get; set; }
        public string? Buy_from_Vendor_Name { get; set; }
        public string? Pay_to_Vendor_No { get; set; }

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }

        /// <summary>When the goods are due; copied onto every line created on this document.</summary>
        public DateOnly? Expected_Receipt_Date { get; set; }

        public string? Vendor_Invoice_No { get; set; }
        public string? Currency_Code { get; set; }
        public string? Payment_Terms_Code { get; set; }
        public string? Payment_Method_Code { get; set; }

        /// <summary>Copied from the vendor when they are picked; posting reads it here.</summary>
        public string? Vendor_Posting_Group { get; set; }

        /// <summary>Why the document exists; a price rule may charge the types differently.</summary>
        public string? Purch_Order_Type { get; set; }
        /// <summary>Where the document belongs; shown on the card, never edited there.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        public string? Location_Code { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
        public string? Status { get; set; }
        public string? Order_No { get; set; }
        public string? Quote_No { get; set; }

        public string? General_Group_Code { get; set; }
        public string? VAT_Group_Code { get; set; }

        /// <summary>
        /// The line types the new-line row offers, in the order they are shown. They live
        /// here rather than in the view, so the server decides both what can be picked and
        /// what is picked to begin with.
        /// </summary>
        public IReadOnlyList<string> LineTypes { get; set; } = Array.Empty<string>();

        /// <summary>
        /// The type a new, empty line starts as (see <see cref="CARDIS.Models.DocumentLineTypes"/>).
        /// Decided on the server; the card only shows it, so a line added without JavaScript
        /// starts as the same type.
        /// </summary>
        public string DefaultLineType { get; set; } = CARDIS.Models.DocumentLineTypes.Item;

        /// <summary>
        /// What the new-line quantity box starts at, worked out from
        /// <see cref="DefaultLineType"/>. The card only shows it; the server fills the same
        /// value in when the box arrives empty.
        /// </summary>
        public decimal? DefaultQuantity =>
            CARDIS.Models.DocumentLineTypes.DefaultQuantityFor(DefaultLineType);

        public List<PurchaseLineRowViewModel> Lines { get; set; } = new();
    }
}
