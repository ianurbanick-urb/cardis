using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Vendor_posting_group")]
    public class VendorPostingGroup
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(20)]
        public string? Payables_Account { get; set; }

        public ChartOfAccounts? PayablesAccount { get; set; }
    }
}
