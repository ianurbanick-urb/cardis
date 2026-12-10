using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Payment_term")]
    public class PaymentTerm
    {
        [Key]
        [StringLength(10)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        /// <summary>
        /// Days from the document date to the due date. Empty means the term says nothing
        /// about timing, and a document's Due_Date is then left for someone to write.
        /// </summary>
        public int? Due_Date_Days { get; set; }
    }
}
