using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A branch of the company. The table has been there all along (Location and Customer point
    /// at it); the user card is the first page that needs to read it, to offer the branch a user
    /// belongs to.
    /// </summary>
    [Table("Branch")]
    public class Branch
    {
        [Key]
        public Guid BranchID { get; set; }

        public Guid? TenantID { get; set; }

        [StringLength(200)]
        public string? Description { get; set; }
    }
}
