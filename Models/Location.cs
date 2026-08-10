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
    }
}
