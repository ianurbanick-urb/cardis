using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Address_link")]
    public class AddressLink
    {
        public int AddressID { get; set; }

        public Address? Address { get; set; }

        [StringLength(20)]
        public string LinkTypeCode { get; set; } = "";

        public AddressLinkType? AddressLinkType { get; set; }

        public Guid EntityID { get; set; }

        [StringLength(20)]
        public string AddressTypeCode { get; set; } = "PRIMARY";

        public AddressType? AddressType { get; set; }
    }
}
