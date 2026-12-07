using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Chart_of_Accounts")]
    public class ChartOfAccounts
    {
        [Key]
        [StringLength(20)]
        public string Account_No { get; set; } = "";

        [Required]
        [StringLength(100)]
        public string Description { get; set; } = "";

        [StringLength(10)]
        public string? Account_Class { get; set; }

        [StringLength(10)]
        public string? VAT_Group_Code { get; set; }

        public VatGroup? VatGroup { get; set; }
    }
}
