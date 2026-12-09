using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A block of the home feed. Which blocks exist is configured here; what each one lists is
    /// an IHomeWidget implementation registered under the same Code.
    /// </summary>
    [Table("Home_Widget")]
    public class HomeWidget
    {
        [Key]
        [StringLength(30)]
        public string Code { get; set; } = "";

        [StringLength(100)]
        public string? Title { get; set; }

        /// <summary>Nakup / Prodej / Servis - the home page's tabs.</summary>
        [StringLength(10)]
        public string? Category { get; set; }

        public int Sort_Order { get; set; }
    }
}
