using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Role_Home_Widget")]
    public class RoleHomeWidget
    {
        [StringLength(30)]
        public string Role_Code { get; set; } = "";

        [StringLength(30)]
        public string Widget_Code { get; set; } = "";

        public int Sort_Order { get; set; }

        public Role? Role { get; set; }
        public HomeWidget? HomeWidget { get; set; }
    }
}
