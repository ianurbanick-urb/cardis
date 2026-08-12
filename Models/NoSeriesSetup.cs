using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("NoSeriesSetup")]
    public class NoSeriesSetup
    {
        [Key]
        [StringLength(30)]
        public string RegisterCode { get; set; } = "";

        [StringLength(20)]
        public string? NoSeriesCode { get; set; }

        public NumberSeries? NumberSeries { get; set; }
    }
}
