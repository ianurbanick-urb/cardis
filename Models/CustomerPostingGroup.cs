using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Customer_posting_group")]
    public class CustomerPostingGroup
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(100)]
        public string? Description { get; set; }

        [StringLength(20)]
        public string? Receivables_Account { get; set; }

        public ChartOfAccounts? ReceivablesAccount { get; set; }
    }
}
