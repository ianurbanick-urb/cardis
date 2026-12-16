using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A queue of "this needs ordering", kept between what somebody promised a customer and
    /// what actually gets ordered from a vendor.
    ///
    /// Deliberately not a purchase order and deliberately not in the purchase tables: an
    /// order is a commitment to a vendor, and half of what lands here will be merged, split
    /// or dropped before anyone commits to anything.
    /// </summary>
    [Table("Requirement_Worksheet")]
    public class RequirementWorksheet
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(10)]
        public string? Location_Code { get; set; }

        /// <summary>The order type every new line of this worksheet starts with.</summary>
        [StringLength(10)]
        public string? Default_Order_Type { get; set; }

        /// <summary>
        /// The worksheet a location's reservations fall into when nothing covers them, for a
        /// location nobody has told otherwise. Created on demand, so a new location does not
        /// need anybody to remember this.
        ///
        /// The location's own Worksheet_Code_Stock / _Urgent wins over this: ask the location
        /// through WorksheetCodeFor, and reach for this only when there is no location to ask.
        /// </summary>
        public static string DefaultCodeFor(string locationCode, string kind = WorksheetKind.Stock) =>
            string.Equals(kind, WorksheetKind.Urgent, StringComparison.OrdinalIgnoreCase)
                ? $"RYCHLE-{locationCode}"
                : $"DILY-{locationCode}";

        public static string DefaultDescriptionFor(
            string? locationDescription, string locationCode, string kind = WorksheetKind.Stock)
        {
            var name = string.IsNullOrWhiteSpace(locationDescription) ? locationCode : locationDescription;
            var what = string.Equals(kind, WorksheetKind.Urgent, StringComparison.OrdinalIgnoreCase)
                ? "Rychlé díly"
                : "Díly";

            return Truncate($"{what} {name}", 50);
        }

        /// <summary>
        /// What a worksheet of this kind orders on. A requirement off a sales order is
        /// somebody's order rather than stock replenishment; the fast one is somebody waiting.
        /// </summary>
        public static string DefaultOrderTypeFor(string kind) =>
            string.Equals(kind, WorksheetKind.Urgent, StringComparison.OrdinalIgnoreCase)
                ? PurchOrderTypeCodes.Urgent
                : PurchOrderTypeCodes.Customer;

        private static string Truncate(string value, int length) =>
            value.Length <= length ? value : value[..length];
    }

    /// <summary>
    /// One line of the queue. Reserved_Quantity is what sales orders have promised through
    /// reservations, Extra_Quantity is what the buyer added on top because the vendor is
    /// being ordered from anyway, and Quantity is the sum - what will actually be ordered.
    /// </summary>
    [Table("Requirement_Worksheet_Line")]
    public class RequirementWorksheetLine
    {
        [StringLength(20)]
        public string Worksheet_Code { get; set; } = "";

        public int Line_No { get; set; }

        [StringLength(20)]
        public string? Item_No { get; set; }

        [StringLength(20)]
        public string? Make_Code { get; set; }

        [StringLength(100)]
        public string? Description { get; set; }

        [StringLength(10)]
        public string? Location_Code { get; set; }

        [StringLength(10)]
        public string? Unit_of_Measure { get; set; }

        /// <summary>
        /// The sum of the open Worksheet reservations that name this line. A cache of the
        /// entries, like every other Reserved_Quantity in CARDIS: always recomputed, never
        /// incremented.
        /// </summary>
        public decimal Reserved_Quantity { get; set; }

        public decimal Extra_Quantity { get; set; }

        /// <summary>Always Reserved_Quantity + Extra_Quantity.</summary>
        public decimal Quantity { get; set; }

        [StringLength(20)]
        public string? Vendor_No { get; set; }

        [StringLength(10)]
        public string? Purch_Order_Type { get; set; }

        public DateOnly? Needed_Date { get; set; }

        public decimal? Unit_Cost { get; set; }

        [StringLength(15)]
        public string? Source { get; set; }

        [StringLength(50)]
        public string? Created_By { get; set; }

        public DateTime Created_Date { get; set; } = DateTime.Now;

        public Item? Item { get; set; }
    }

    /// <summary>
    /// Which of a location's two worksheets a requirement belongs in. Not a catalogue and not
    /// a column: it is the question the caller asks the location, and the location answers
    /// with a worksheet code.
    /// </summary>
    public static class WorksheetKind
    {
        /// <summary>The ordinary queue: Auto and "Jen sešit" land here.</summary>
        public const string Stock = "Stock";

        /// <summary>The fast queue: "Jen sešit - rychlý" lands here.</summary>
        public const string Urgent = "Urgent";

        public static readonly string[] All = { Stock, Urgent };

        public static string Describe(string? kind) => kind switch
        {
            Stock => "Skladový sešit",
            Urgent => "Rychlý sešit",
            _ => kind ?? ""
        };
    }

    /// <summary>
    /// The order-type codes this code reaches for by name. The catalogue itself is
    /// Purch_Order_Type and the user may add to it; these three are the ones CARDIS decides
    /// with, so a wrong one here is a bug rather than a setup question.
    /// </summary>
    public static class PurchOrderTypeCodes
    {
        /// <summary>Stock replenishment.</summary>
        public const string Stock = "STOCK";

        /// <summary>Somebody ordered it.</summary>
        public const string Customer = "ZAKAZ";

        /// <summary>Somebody is waiting for it.</summary>
        public const string Urgent = "URGENT";
    }

    /// <summary>Where a worksheet line came from, which decides whether it may be dropped.</summary>
    public static class RequirementSource
    {
        /// <summary>A sales order reservation nothing else could cover.</summary>
        public const string Reservation = "Reservation";

        /// <summary>Below its minimum on the shelf. Nothing writes this yet.</summary>
        public const string MinStock = "MinStock";

        /// <summary>Somebody put it there.</summary>
        public const string Manual = "Manual";

        public static readonly string[] All = { Reservation, MinStock, Manual };

        public static string Describe(string? source) => source switch
        {
            Reservation => "Rezervace",
            MinStock => "Minimální zásoba",
            Manual => "Ručně",
            _ => source ?? ""
        };
    }
}
