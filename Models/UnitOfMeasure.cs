using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>The unit goods are counted in: KS, SADA, BAL, L, KG, M.</summary>
    [Table("Unit_of_Measure")]
    public class UnitOfMeasure
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }
    }
}
