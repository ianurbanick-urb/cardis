using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One thing a user can be allowed to do. Codes read Area.Document.Action, e.g.
    /// Sales.Order.Post - the catalogue is seeded by the migration and read by the
    /// "Role a práva" page.
    /// </summary>
    [Table("Permission")]
    public class Permission
    {
        [Key]
        [StringLength(60)]
        public string Code { get; set; } = "";

        [StringLength(30)]
        public string? Area { get; set; }

        [StringLength(200)]
        public string? Description { get; set; }

        public int Sort_Order { get; set; }
    }
}
