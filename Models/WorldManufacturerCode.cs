using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("World_manufacturer_code")]
    public class WorldManufacturerCode
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(20)]
        public string? Make { get; set; }

        public Make? MakeLookup { get; set; }

        [StringLength(20)]
        public string? Default_Model { get; set; }

        public VehicleModel? DefaultModel { get; set; }
    }
}
