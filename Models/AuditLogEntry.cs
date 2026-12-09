using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// Who did what: sign-ins (successful and not) and changes to users, roles and rights.
    /// </summary>
    [Table("Audit_Log")]
    public class AuditLogEntry
    {
        [Key]
        public int Entry_No { get; set; }

        public DateTime Timestamp { get; set; }

        [StringLength(256)]
        public string? User_Name { get; set; }

        /// <summary>What was touched: User, Role, Permission, Sign-in.</summary>
        [StringLength(50)]
        public string? Entity { get; set; }

        [StringLength(100)]
        public string? Entity_Key { get; set; }

        [StringLength(50)]
        public string? Action { get; set; }

        public string? Details { get; set; }
    }
}
