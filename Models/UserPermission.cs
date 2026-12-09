using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// An exception for one user. Is_Granted = 1 adds a right the roles do not give,
    /// Is_Granted = 0 takes one away - and the deny wins over every role.
    /// </summary>
    [Table("User_Permission")]
    public class UserPermission
    {
        [StringLength(450)]
        public string User_Id { get; set; } = "";

        [StringLength(60)]
        public string Permission_Code { get; set; } = "";

        public bool Is_Granted { get; set; }

        public ApplicationUser? User { get; set; }
        public Permission? Permission { get; set; }
    }
}
