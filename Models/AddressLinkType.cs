using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Address_link_types")]
    public class AddressLinkType
    {
        [Key]
        [StringLength(20)]
        public string code { get; set; } = "";

        [Required]
        [StringLength(50)]
        public string description { get; set; } = "";
    }
}
