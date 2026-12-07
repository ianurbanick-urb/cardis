using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("GL_Entry")]
    public class GLEntry
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Entry_No { get; set; }

        public DateOnly Posting_Date { get; set; }

        [StringLength(20)]
        public string Document_No { get; set; } = "";

        [StringLength(20)]
        public string? Document_Type { get; set; }

        [StringLength(20)]
        public string Account_No { get; set; } = "";

        public ChartOfAccounts? Account { get; set; }

        public decimal Debit_Amount { get; set; }
        public decimal Credit_Amount { get; set; }

        [StringLength(100)]
        public string? Description { get; set; }
    }
}
