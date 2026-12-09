using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// A service document (Quote / Order / Invoice / Credit Memo), built from the same
    /// template as <see cref="SalesInvoiceHeader"/>. What it has on top of the sales header
    /// is <see cref="VIN"/> - the vehicle being serviced.
    /// </summary>
    [Table("Service_Header")]
    public class ServiceHeader
    {
        [StringLength(50)]
        public string Document_Type { get; set; } = "Order";

        [StringLength(20)]
        public string Document_No { get; set; } = "";

        [StringLength(20)]
        public string? Order_No { get; set; }

        [StringLength(20)]
        public string? Quote_No { get; set; }

        public DateOnly? Posting_Date { get; set; }
        public DateOnly? Document_Date { get; set; }
        public DateOnly? Due_Date { get; set; }

        [StringLength(20)]
        public string? Customer_No { get; set; }

        public Customer? Customer { get; set; }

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

        [StringLength(10)]
        public string? Payment_Terms_Code { get; set; }

        public PaymentTerm? PaymentTerm { get; set; }

        [StringLength(10)]
        public string? Payment_Method_Code { get; set; }

        public PaymentMethod? PaymentMethod { get; set; }

        [StringLength(20)]
        public string? Location_Code { get; set; }

        public Location? Location { get; set; }

        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }

        [StringLength(20)]
        public string Status { get; set; } = "Draft";

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }
    }
}
