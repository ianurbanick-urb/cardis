using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Titles")]
    public class Title
    {
        [Key]
        [StringLength(10)]
        public string code { get; set; } = "";

        [StringLength(20)]
        public string? description { get; set; }
    }
}
