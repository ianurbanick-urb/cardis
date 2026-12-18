using System.ComponentModel.DataAnnotations;
using System.Linq;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;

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

        /// <summary>
        /// Who the invoice is made out to. The same as the customer unless someone says
        /// otherwise - a fleet whose bills go to its leasing company, say.
        /// </summary>
        public string? Bill_to_Customer_No { get; set; }
        public string? Bill_to_Customer_Name { get; set; }

        /// <summary>The contact on the document, taken from the payer when they are picked.</summary>
        [StringLength(30)]
        public string? Phone_No { get; set; }

        [StringLength(100)]
        [EmailAddress(ErrorMessage = "Zadejte platný e-mail.")]
        public string? E_Mail { get; set; }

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

        public List<SalesInvoiceLineRowViewModel> Lines { get; set; } = new();

        /// <summary>
        /// Whether this card shows reservations at all. Only a sales order promises goods -
        /// a quote has not been agreed to, and an invoice or credit memo is the settlement,
        /// not the promise.
        /// </summary>
        public bool ReservationsApply { get; set; }

        /// <summary>Sales.Order.Reserve: may offer Automaticky, Jen sklad and Jen sešit.</summary>
        public bool CanReserve { get; set; }

        /// <summary>Sales.Order.CancelReservation: may offer Zrušit rezervaci.</summary>
        public bool CanCancelReservation { get; set; }

        /// <summary>
        /// The button is drawn for anybody holding either right; which options it carries
        /// is then decided per right, so somebody who may only cancel does not see a menu
        /// of things the server would refuse.
        /// </summary>
        public bool ShowReservationButton => ReservationsApply && (CanReserve || CanCancelReservation);

        /// <summary>How many lines a reserve or cancel would consider, for the button label.</summary>
        public int ReservableLineCount => Lines.Count(l => l.Reservable);

        /// <summary>Sales.Shipment.Post: may run Vydat from the order.</summary>
        public bool CanShip { get; set; }

        /// <summary>Same gate as the reservation button: only an open order ships.</summary>
        public bool ShowShipButton => ReservationsApply && CanShip;

        /// <summary>
        /// How many Item lines still have something outstanding, and of those, how many have
        /// at least some stock free right now - "Vydat (dostupné: 3 z 4 řádků)". Set by
        /// SalesInvoiceHeadersController.ShipCountsAsync; zero until it runs.
        /// </summary>
        public int ShipOutstandingLineCount { get; set; }

        public int ShipAvailableLineCount { get; set; }

        // ------------------------------------------------------------------
        // The new card's skeleton (Views/SalesInvoiceHeaders/OrderCard.cshtml). Built on the
        // server so another document type can build the same two objects and get the same
        // card; ValidateNever because nothing posts them back and a bound-but-absent graph
        // would otherwise be validated as though the card had sent it.
        // ------------------------------------------------------------------

        [ValidateNever]
        public DocumentTitleBarViewModel? TitleBar { get; set; }

        [ValidateNever]
        public DocumentLinesViewModel? LinesPanel { get; set; }

        /// <summary>The customer's name as the title shows it; null means none is picked.</summary>
        public string? CustomerDisplayName { get; set; }

        /// <summary>
        /// IČ and DIČ, copied from the customer for the card to show beside their number.
        /// Read-only: they are the customer's, and the document keeps no column for them -
        /// which is also why they are refreshed in the browser when the customer changes.
        /// </summary>
        public string? CustomerRegistrationNo { get; set; }
        public string? CustomerVatRegistrationNo { get; set; }

        /// <summary>Branch and location spelled out - the card shows them, never edits them.</summary>
        public string? BranchDisplay { get; set; }
        public string? LocationDisplay { get; set; }

        /// <summary>
        /// Who is selling. The document's own salesperson when it has one, otherwise the
        /// signed-in user - which is also what the document was stamped with when it was
        /// created, so the two agree.
        /// </summary>
        public string? SalespersonDisplay { get; set; }
    }
}
