using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Labor")]
    public class Labor
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(10)]
        public string? VAT_Group_Code { get; set; }

        public VatGroup? VatGroup { get; set; }

        /// <summary>
        /// Drives the Sales Account a labor line posts to (General Posting Setup is keyed by
        /// General Group x Product Group) and is pulled onto the line automatically, the same
        /// way <see cref="Item.Product_Group"/> is.
        /// </summary>
        [StringLength(20)]
        public string? Product_Group_Code { get; set; }

        public ProductGroup? ProductGroup { get; set; }
    }
}
