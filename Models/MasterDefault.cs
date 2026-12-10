using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One answer the manufacturer's catalogue cannot give: which product group, VAT group
    /// or unit a record created from it should get. Written per make and record type, so
    /// the same part number from two makes can be booked differently.
    ///
    /// An empty <see cref="Make_Code"/> is the answer for every make; a row carrying a make
    /// of its own overrides it. That is the convention the pricing tables already use.
    /// </summary>
    [Table("Master_Default")]
    public class MasterDefault
    {
        /// <summary>Empty means every make.</summary>
        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        /// <summary>Item, Model or Labor.</summary>
        [StringLength(10)]
        public string Record_Type { get; set; } = "";

        /// <summary>The column on the target table, as <c>MasterFieldCatalog</c> names it.</summary>
        [StringLength(50)]
        public string Field_Name { get; set; } = "";

        [StringLength(100)]
        public string? Default_Value { get; set; }
    }
}
