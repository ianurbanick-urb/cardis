using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Number_Series")]
    public class NumberSeries
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(100)]
        public string? Description { get; set; }

        public bool DefaultNos { get; set; }
        public bool ManualNos { get; set; }
    }
}