using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A translation of what the manufacturer's catalogue says into what this dealer books.
    /// The catalogue calls a product group BMW-OEM; here it is BMW. Without this, every
    /// catalogue would have to be loaded in the dealer's own vocabulary, which no
    /// manufacturer is going to do.
    ///
    /// <see cref="Source_Field"/> is what makes a derived value possible: the category can
    /// be read off the group of parts, so a row can say "group A means spare parts" even
    /// though the catalogue never mentions a category at all. Empty means the value is read
    /// from the field being set.
    ///
    /// An empty <see cref="Make_Code"/> is the translation for every make; a row carrying a
    /// make of its own overrides it, the same convention as Master_Default.
    /// </summary>
    [Table("Master_Value_Convert")]
    public class MasterValueConvert
    {
        /// <summary>Empty means every make.</summary>
        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        /// <summary>Item, Model or Labor.</summary>
        [StringLength(10)]
        public string Record_Type { get; set; } = "";

        /// <summary>The field being set.</summary>
        [StringLength(50)]
        public string Field_Name { get; set; } = "";

        /// <summary>Which master field the value is read from; empty means Field_Name.</summary>
        [StringLength(50)]
        public string Source_Field { get; set; } = "";

        /// <summary>What the catalogue says.</summary>
        [StringLength(100)]
        public string Master_Value { get; set; } = "";

        /// <summary>What it becomes here.</summary>
        [StringLength(100)]
        public string? Converted_Value { get; set; }
    }
}
