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

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        /// <summary>The location the document was made at; the number series follows it.</summary>
        [StringLength(40)]
        public string? Location_Code { get; set; }
    }
}
