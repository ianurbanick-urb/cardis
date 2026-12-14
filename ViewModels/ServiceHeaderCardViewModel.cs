using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class ServiceHeaderCardViewModel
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

        public string? Customer_No { get; set; }
        public string? Sell_to_Customer_Name { get; set; }

        /// <summary>The vehicle being serviced - what a service document has over a sales one.</summary>
        public string? VIN { get; set; }

        /// <summary>Read-only, for showing which vehicle the VIN on the card refers to.</summary>
        public string? VehicleDescription { get; set; }

        public string? General_Group_Code { get; set; }
        public string? VAT_Group_Code { get; set; }
        public string? Currency_Code { get; set; }
        public string? Payment_Terms_Code { get; set; }
        public string? Payment_Method_Code { get; set; }
        /// <summary>Where the document belongs; shown on the card, never edited there.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        public string? Location_Code { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
        public string? Status { get; set; }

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

        public List<ServiceLineRowViewModel> Lines { get; set; } = new();
    }
}
