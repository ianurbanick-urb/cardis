using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// Which number series a branch uses at a location for one kind of document. The older
    /// NoSeriesSetup held one row per register for the whole company; a document number now
    /// says where it was made, so the assignment is per branch and location.
    /// </summary>
    [Table("No_Series_Setup")]
    public class BranchNoSeriesSetup
    {
        [StringLength(10)]
        public string Branch_ID { get; set; } = "";

        [StringLength(40)]
        public string Location_Code { get; set; } = "";

        [StringLength(60)]
        public string Register_Code { get; set; } = "";

        [StringLength(40)]
        public string? No_Series_Code { get; set; }

        public NumberSeries? NumberSeries { get; set; }
    }
}
