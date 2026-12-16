using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Location")]
    public class Location
    {
        [Key]
        public int LocationID { get; set; }

        public Guid BranchID { get; set; }

        [Required]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [Required]
        [StringLength(100)]
        public string Description { get; set; } = "";

        /// <summary>
        /// The worksheet an ordinary reservation falls into when neither the shelf nor an
        /// open order could cover it. Empty means the convention, DILY-&lt;code&gt;.
        /// </summary>
        [StringLength(20)]
        public string? Worksheet_Code_Stock { get; set; }

        /// <summary>
        /// The worksheet "Jen sešit - rychlý" falls into, for a part the customer is waiting
        /// on. Empty means the convention, RYCHLE-&lt;code&gt;.
        /// </summary>
        [StringLength(20)]
        public string? Worksheet_Code_Urgent { get; set; }

        /// <summary>
        /// The worksheet code this location uses for a kind of requirement: what is set on
        /// the location, or the convention when nobody set anything.
        /// </summary>
        public string WorksheetCodeFor(string kind)
        {
            var set = string.Equals(kind, WorksheetKind.Urgent, StringComparison.OrdinalIgnoreCase)
                ? Worksheet_Code_Urgent
                : Worksheet_Code_Stock;

            return string.IsNullOrWhiteSpace(set)
                ? RequirementWorksheet.DefaultCodeFor(Code, kind)
                : set.Trim();
        }
    }
}
