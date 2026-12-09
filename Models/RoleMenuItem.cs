using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>Which role sees which menu item; a user's menu is the union over their roles.</summary>
    [Table("Role_Menu_Item")]
    // Superseded by Menu_Item.Required_Permission: the menu is drawn from the user's rights,
    // not from this assignment. The table and the model are kept so the old mapping is still
    // readable, but nothing reads them at runtime any more.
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
