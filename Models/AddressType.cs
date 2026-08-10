using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("AddressType")]
    public class AddressType
    {
        [Key]
        [StringLength(20)]
        public string AddressTypeCode { get; set; } = "";

        [Required]
        [StringLength(100)]
        public string Description { get; set; } = "";
    }
}
