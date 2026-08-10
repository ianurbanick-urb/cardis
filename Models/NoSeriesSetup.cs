using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("No_Series_Setup")]
    public class NoSeriesSetup
    {
        [StringLength(10)]
        public string Branch_ID { get; set; } = "";

        [StringLength(10)]
        public string Location { get; set; } = "";

        [StringLength(20)]
        public string Document_Type { get; set; } = "";

        [StringLength(20)]
        public string? No_Series { get; set; }
    }
}
