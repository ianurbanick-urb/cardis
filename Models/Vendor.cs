using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Vendor")]
    public class Vendor
    {
        [Key]
        [StringLength(20)]
        public string No { get; set; } = "";

        [StringLength(100)]
        public string? Name { get; set; }
    }
}
