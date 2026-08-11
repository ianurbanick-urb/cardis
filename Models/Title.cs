using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Titles")]
    public class Title
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(20)]
        public string? Description { get; set; }
    }
}
