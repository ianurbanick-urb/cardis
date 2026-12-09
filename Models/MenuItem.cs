using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>One navigable page of the application, as the left menu shows it.</summary>
    [Table("Menu_Item")]
    public class MenuItem
    {
        [Key]
        [StringLength(30)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Group_Name { get; set; }

        [StringLength(50)]
        public string? Title { get; set; }

        [StringLength(50)]
        public string? Controller { get; set; }

        [StringLength(50)]
        public string? Action { get; set; }

        /// <summary>
        /// Route data the page needs beyond controller/action, as "key=value" pairs separated
        /// by ampersands - the document lists are one controller per family, told apart by
        /// documentType (e.g. "documentType=Order").
        /// </summary>
        [StringLength(200)]
        public string? Route_Values { get; set; }

        /// <summary>Bootstrap Icons class, e.g. "bi-cart-check".</summary>
        [StringLength(50)]
        public string? Icon { get; set; }

        public int Sort_Order { get; set; }

        /// <summary>
        /// The page keeps its row and its role assignments, but the left menu does not draw
        /// it - it is reached somewhere else, the settings pages from the Setup hub.
        /// </summary>
        public bool Hidden { get; set; }

        /// <summary>
        /// The menu draws the item only for users who hold this permission. Empty means every
        /// signed-in user sees it.
        /// </summary>
        [StringLength(60)]
        public string? Required_Permission { get; set; }
    }
}
