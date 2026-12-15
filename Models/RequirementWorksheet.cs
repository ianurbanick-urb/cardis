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
        /// The worksheet a location's reservations fall into when nothing covers them.
        /// Created on demand, so a new location does not need anybody to remember this.
        /// </summary>
        public static string DefaultCodeFor(string locationCode) => $"DILY-{locationCode}";

        public static string DefaultDescriptionFor(string? locationDescription, string locationCode)
        {
            var name = string.IsNullOrWhiteSpace(locationDescription) ? locationCode : locationDescription;

            return Truncate($"Díly {name}", 50);
        }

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
