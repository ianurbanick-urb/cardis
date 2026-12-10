using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One tile of the Setup hub (Setup/Index), grouped by <see cref="Area"/>. Adding a
    /// settings page to the hub is a row here - the same way Menu_Item drives the left menu.
    /// </summary>
    [Table("Setup_Item")]
    public class SetupItem
    {
        [Key]
        [StringLength(30)]
        public string Code { get; set; } = "";

        /// <summary>Obecné / Účetnictví / Prodej / Nákup / Sklad / Vozidla / Systém.</summary>
        [StringLength(30)]
        public string? Area { get; set; }

        [StringLength(100)]
        public string? Title { get; set; }

        /// <summary>One line on the tile saying what the page is for.</summary>
        [StringLength(200)]
        public string? Description { get; set; }

        [StringLength(50)]
        public string? Controller { get; set; }

        [StringLength(50)]
        public string? Action { get; set; }

        public int Sort_Order { get; set; }

        /// <summary>The tile is shown only to users holding this permission; empty means all.</summary>
        [StringLength(60)]
        public string? Required_Permission { get; set; }

        /// <summary>
        /// The order the hub lays the areas out in. An area that has no tile is not shown at
        /// all; an area not listed here lands at the end.
        /// </summary>
        public static readonly string[] Areas =
        {
            "Obecné",
            "Účetnictví",
            "Prodej",
            "Nákup",
            "Sklad",
            "Cenotvorba",
            "Vozidla",
            "Systém"
        };

        public static int AreaOrder(string? area)
        {
            var index = Array.IndexOf(Areas, area ?? "");

            return index < 0 ? Areas.Length : index;
        }
    }
}
