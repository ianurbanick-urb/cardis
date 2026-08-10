using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Make")]
    public class Make
    {
        [Key]
        [StringLength(20)]
        public string code { get; set; } = "";

        [StringLength(50)]
        public string? description { get; set; }

        [StringLength(20)]
        public string? Warranty { get; set; }

        [StringLength(20)]
        public string? Serv_Contract { get; set; }
    }
}
