using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("VAT_group")]
    public class VatGroup
    {
        [Key]
        [StringLength(10)]
        public string code { get; set; } = "";

        [StringLength(100)]
        public string? description { get; set; }
    }
}
