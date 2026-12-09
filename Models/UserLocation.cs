using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A location the user may work with. An active user needs at least one and exactly one
    /// default - checked when the user is saved, not by the database.
    /// </summary>
    [Table("User_Location")]
    public class UserLocation
    {
        [StringLength(450)]
        public string User_Id { get; set; } = "";

        [StringLength(40)]
        public string Location_Code { get; set; } = "";

        public bool Is_Default { get; set; }

        public ApplicationUser? User { get; set; }
    }
}
