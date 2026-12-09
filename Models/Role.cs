using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A role a user can hold. There is no login yet, so the current role comes from a
    /// development-only switch in the top bar (see ICurrentRoleService).
    /// </summary>
    [Table("Role")]
    public class Role
    {
        [Key]
        [StringLength(30)]
        public string Code { get; set; } = "";

        [StringLength(100)]
        public string? Description { get; set; }
    }
}
