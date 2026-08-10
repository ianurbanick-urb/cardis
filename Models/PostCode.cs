using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Post_code")]
    public class PostCode
    {
        [Key]
        [StringLength(20)]
        public string code { get; set; } = "";

        public int? area { get; set; }

        [StringLength(100)]
        public string? city { get; set; }

        [StringLength(10)]
        public string? country_code { get; set; }

        public Country? Country { get; set; }
    }
}
