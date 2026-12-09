using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A role a user can hold, assigned in User_Role. What the role may do is in
    /// Role_Permission; the role itself also decides which home-page widgets a user sees.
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
