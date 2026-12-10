using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One part of the manufacturer's catalogue. This is where a stock Item is created
    /// from, and it carries no quantity, cost or location of its own - a catalogue says
    /// what exists and what it is called, not what the dealer happens to have.
    ///
    /// Keyed by make and number together: two makes number their parts independently, so
    /// the same number means a different part under each.
    /// </summary>
    [Table("Item_Master")]
    public class ItemMaster
    {
        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        [StringLength(20)]
        public string No_ { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(50)]
        public string? Description_2 { get; set; }

        [StringLength(50)]
        public string? Search_Description { get; set; }

        [StringLength(10)]
        public string? Base_Unit_of_Measure { get; set; }

        /// <summary>The manufacturer's own grouping, as it arrives from Navision.</summary>
        [StringLength(10)]
        public string? Item_Group { get; set; }

        [StringLength(20)]
        public string? Product_Group { get; set; }

        [StringLength(20)]
        public string? VAT_Group { get; set; }

        /// <summary>The part number this one supersedes.</summary>
        [StringLength(20)]
        public string? Replaced_No { get; set; }

        /// <summary>An equivalent part that may be supplied instead.</summary>
        [StringLength(20)]
        public string? Alternative_No { get; set; }

        public decimal? Minimum_Quantity { get; set; }

        public decimal? Weight { get; set; }

        public decimal? Gross_Weight { get; set; }

        /// <summary>Free text from the manufacturer: which vehicles the part fits.</summary>
        [StringLength(80)]
        public string? Vehicle_Type { get; set; }

        [StringLength(20)]
        public string? Vendor_No { get; set; }

        public bool Blocked { get; set; }

        public DateOnly? Last_Date_Modified { get; set; }
    }
}
