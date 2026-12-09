using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Posted_Service_Header")]
    public class PostedServiceHeader
    {
        [Key]
        [StringLength(20)]
        public string Document_No { get; set; } = "";

        [StringLength(50)]
        public string Document_Type { get; set; } = "Invoice";

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }

        [StringLength(20)]
        public string? Customer_No { get; set; }

        [StringLength(100)]
        public string? Sell_to_Customer_Name { get; set; }

        [StringLength(20)]
        public string? VIN { get; set; }

        public Vehicle? Vehicle { get; set; }

        [StringLength(10)]
        public string? General_Group_Code { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Group_Code { get; set; }

        public VatGroup? VatGroup { get; set; }

        [StringLength(10)]
        public string? Currency_Code { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        public DateTime Posted_At { get; set; } = DateTime.Now;

        [StringLength(50)]
        public string? Posted_By { get; set; }

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }

        /// <summary>The location the document was made at; the number series follows it.</summary>
        [StringLength(40)]
        public string? Location_Code { get; set; }
    }
}
