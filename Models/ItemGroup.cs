using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A band of parts within one make - A through K at BMW, the same letters at
    /// Mercedes-Benz but a different list. Pricing rules are written per band, which is
    /// why the make is part of the key: group "B" means nothing on its own.
    /// </summary>
    [Table("Item_Group")]
    public class ItemGroup
    {
        [StringLength(20)]
        public string Make_Code { get; set; } = "";

        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }
    }
}
