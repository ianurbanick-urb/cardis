using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>Which role sees which menu item; a user's menu is the union over their roles.</summary>
    [Table("Role_Menu_Item")]
    public class RoleMenuItem
    {
        [StringLength(30)]
        public string Role_Code { get; set; } = "";

        [StringLength(30)]
        public string Menu_Item_Code { get; set; } = "";

        public Role? Role { get; set; }
        public MenuItem? MenuItem { get; set; }
    }
}
