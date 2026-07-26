using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("CustomerSetup")]
    public class CustomerSetup
    {
        [Key]
        public int ID { get; set; }

        [StringLength(20)]
        public string? CustomerNos { get; set; }

        [StringLength(20)]
        public string? DefaultCustomerPostingGroup { get; set; }

        [StringLength(20)]
        public string? DefaultCustomerPriceGroup { get; set; }

        [StringLength(40)]
        public string? DefaultCustomerDiscGroup { get; set; }

        [StringLength(20)]
        public string? DefaultPaymentTermsCode { get; set; }

        [StringLength(20)]
        public string? DefaultPaymentMethodCode { get; set; }

        [StringLength(20)]
        public string? DefaultCurrencyCode { get; set; }
    }
}