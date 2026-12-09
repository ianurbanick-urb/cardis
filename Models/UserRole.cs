using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>A user can hold several roles; their rights are the union.</summary>
    [Table("User_Role")]
    public class UserRole
    {
        [StringLength(450)]
        public string User_Id { get; set; } = "";

        [StringLength(30)]
        public string Role_Code { get; set; } = "";

        public ApplicationUser? User { get; set; }
        public Role? Role { get; set; }
    }
}
