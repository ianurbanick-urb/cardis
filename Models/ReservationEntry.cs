using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One promise: this much of this item, at this location, is held for this document line
    /// and comes from this particular source - a stock layer the warehouse already has, or a
    /// purchase order line it is still waiting for.
    ///
    /// A reservation is never a number on a location. It names the supply, which is what makes
    /// it answerable: when the goods arrive, the entry says whose they are; when a layer is
    /// sold, the entry says it may not be.
    ///
    /// Rows are never deleted. Fulfilling or re-pointing a reservation closes it, a user
    /// dropping it cancels it, and either way <see cref="Status_Changed_By"/> and
    /// <see cref="Status_Changed_Date"/> record who and when.
    /// </summary>
    [Table("Reservation_Entry")]
    public class ReservationEntry
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Entry_No { get; set; }

        /// <summary>Open / Closed / Canceled - see <see cref="ReservationStatus"/>.</summary>
        [StringLength(10)]
        public string Status { get; set; } = ReservationStatus.Open;

        /// <summary>What kind of supply is on the other end - see <see cref="ReservationType"/>.</summary>
        [StringLength(20)]
        public string Reservation_Type { get; set; } = "";

        [StringLength(20)]
        public string Item_No { get; set; } = "";

        public Item? Item { get; set; }

        [StringLength(10)]
        public string Location_Code { get; set; } = "";

        /// <summary>Always positive. Which side is demand and which is supply is in the types.</summary>
        public decimal Quantity { get; set; }

        /// <summary>The demand side - see <see cref="ReservationSourceType"/>.</summary>
        [StringLength(20)]
        public string Source_Type { get; set; } = "";

        [StringLength(20)]
        public string Source_Document_No { get; set; } = "";

        public int Source_Line_No { get; set; }

        /// <summary>The Item_Ledger_Entry layer held, for <see cref="ReservationType.Stock"/>.</summary>
        public int? Supply_Entry_No { get; set; }

        /// <summary>
        /// The purchase order held, for <see cref="ReservationType.PurchaseLine"/> (later the
        /// requisition worksheet, for <see cref="ReservationType.Worksheet"/>).
        /// </summary>
        [StringLength(20)]
        public string? Supply_Document_No { get; set; }

        public int? Supply_Line_No { get; set; }

        /// <summary>
        /// The entry this one came out of when a reservation was moved to another supply or
        /// split across several. Lets the chain be followed back from a layer to the purchase
        /// order it was promised on before the goods arrived.
        /// </summary>
        public int? Parent_Entry_No { get; set; }

        [StringLength(256)]
        public string? Created_By { get; set; }

        public DateTime Created_Date { get; set; }

        /// <summary>Who last closed or canceled it; equal to Created_By on a fresh entry.</summary>
        [StringLength(256)]
        public string? Status_Changed_By { get; set; }

        public DateTime Status_Changed_Date { get; set; }
    }

    /// <summary>
    /// Open is a live promise, Closed was kept or handed on to another entry, Canceled was
    /// dropped by a user. Only Open counts towards any Reserved_Quantity.
    /// </summary>
    public static class ReservationStatus
    {
        public const string Open = "Open";
        public const string Closed = "Closed";
        public const string Canceled = "Canceled";

        public static readonly string[] All = { Open, Closed, Canceled };

        public static string Describe(string? status) => status switch
        {
            Open => "Otevřená",
            Closed => "Uzavřená",
            Canceled => "Zrušená",
            _ => status ?? ""
        };
    }

    /// <summary>Which kind of supply a reservation points at.</summary>
    public static class ReservationType
    {
        /// <summary>An open Item_Ledger_Entry layer - goods the warehouse already holds.</summary>
        public const string Stock = "Stock";

        /// <summary>A requisition worksheet line. Reserved for the next phase, nothing writes it yet.</summary>
        public const string Worksheet = "Worksheet";

        /// <summary>A purchase order line - goods on their way.</summary>
        public const string PurchaseLine = "PurchaseLine";

        public static readonly string[] All = { Stock, Worksheet, PurchaseLine };

        public static string Describe(string? type) => type switch
        {
            Stock => "Sklad",
            Worksheet => "Sešit požadavků",
            PurchaseLine => "Nákupní objednávka",
            _ => type ?? ""
        };
    }

    /// <summary>Which kind of document line asked for the goods.</summary>
    public static class ReservationSourceType
    {
        public const string SalesLine = "SalesLine";

        /// <summary>Service lines reserve too, once the service module gets there.</summary>
        public const string ServiceLine = "ServiceLine";

        public static readonly string[] All = { SalesLine, ServiceLine };

        public static string Describe(string? type) => type switch
        {
            SalesLine => "Řádek prodejní objednávky",
            ServiceLine => "Řádek servisní zakázky",
            _ => type ?? ""
        };
    }

    /// <summary>Which supply the caller wants used, and in what order.</summary>
    public static class ReservationMode
    {
        /// <summary>Stock, then purchase orders, then the requirement worksheet.</summary>
        public const string Auto = "Auto";
        public const string StockOnly = "StockOnly";
        public const string PurchaseOnly = "PurchaseOnly";

        /// <summary>
        /// Straight into the worksheet, whatever is on the shelf. For a part the customer is
        /// to get new rather than out of whatever happens to be in stock.
        /// </summary>
        public const string WorksheetOnly = "WorksheetOnly";

        /// <summary>
        /// Straight into the location's fast worksheet, on an URGENT order. The same step as
        /// WorksheetOnly, in the queue the buyer works through first.
        /// </summary>
        public const string WorksheetUrgentOnly = "WorksheetUrgentOnly";

        public static readonly string[] All =
            { Auto, StockOnly, PurchaseOnly, WorksheetOnly, WorksheetUrgentOnly };

        /// <summary>Which of the location's worksheets this mode writes into.</summary>
        public static string WorksheetKindOf(string? mode) =>
            string.Equals(mode, WorksheetUrgentOnly, StringComparison.OrdinalIgnoreCase)
                ? WorksheetKind.Urgent
                : WorksheetKind.Stock;

        /// <summary>True for a mode that skips the shelf and open orders entirely.</summary>
        public static bool IsWorksheetOnly(string? mode) =>
            string.Equals(mode, WorksheetOnly, StringComparison.OrdinalIgnoreCase)
            || string.Equals(mode, WorksheetUrgentOnly, StringComparison.OrdinalIgnoreCase);

        public static string Describe(string? mode) => mode switch
        {
            Auto => "Automaticky (sklad, pak nákup, zbytek do sešitu požadavků)",
            StockOnly => "Jen ze skladu",
            PurchaseOnly => "Jen z nákupu",
            WorksheetOnly => "Jen do sešitu požadavků",
            WorksheetUrgentOnly => "Jen do sešitu požadavků - rychlý (URGENT)",
            _ => mode ?? ""
        };
    }
}
