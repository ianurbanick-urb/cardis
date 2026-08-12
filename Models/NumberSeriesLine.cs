using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("NumberSeriesLine")]
    public class NumberSeriesLine
    {
        [Key]
        public int ID { get; set; }

        [StringLength(20)]
        public string SeriesCode { get; set; } = "";

        public DateOnly? StartingDate { get; set; }

        [StringLength(20)]
        public string StartingNo { get; set; } = "";

        [StringLength(20)]
        public string? EndingNo { get; set; }

        [StringLength(20)]
        public string? LastNoUsed { get; set; }

        public DateOnly? LastDateUsed { get; set; }

        public int IncrementByNo { get; set; }

        public NumberSeries? NumberSeries { get; set; }
    }
}