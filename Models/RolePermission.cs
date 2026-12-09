using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Role_Permission")]
    public class RolePermission
    {
        [StringLength(30)]
        public string Role_Code { get; set; } = "";

        [StringLength(60)]
        public string Permission_Code { get; set; } = "";

        public Role? Role { get; set; }
        public Permission? Permission { get; set; }
    }
}
