using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Post_code")]
    public class PostCode
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        public int? Area { get; set; }

        [StringLength(100)]
        public string? City { get; set; }

        [StringLength(10)]
        public string? CountryCode { get; set; }

        public Country? Country { get; set; }
    }
}
