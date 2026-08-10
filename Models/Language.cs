using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Language")]
    public class Language
    {
        [Key]
        [StringLength(10)]
        public string code { get; set; } = "";

        [StringLength(50)]
        public string? description { get; set; }
    }
}
