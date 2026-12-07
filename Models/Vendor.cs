using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Vendor")]
    public class Vendor
    {
        [Key]
        [StringLength(20)]
        public string No_ { get; set; } = "";

        public Guid VendorID { get; set; }

        [StringLength(100)]
        public string? Name { get; set; }

        public Guid TenantID { get; set; }
        public Guid? BranchID { get; set; }

        [StringLength(250)]
        public string? RegisteredName { get; set; }

        [StringLength(20)]
        public string? RegistrationNo { get; set; }

        [StringLength(20)]
        public string? VATRegistrationNo { get; set; }

        [StringLength(20)]
        public string? TaxRegistrationNo { get; set; }

        [StringLength(10)]
        public string? PaymentTermsCode { get; set; }

        public PaymentTerm? PaymentTerm { get; set; }

        [StringLength(10)]
        public string? PaymentMethodCode { get; set; }

        public PaymentMethod? PaymentMethod { get; set; }

        [StringLength(10)]
        public string? CurrencyCode { get; set; }

        [StringLength(10)]
        public string? LanguageCode { get; set; }

        public Language? Language { get; set; }

        [StringLength(10)]
        public string? VATGroupCode { get; set; }

        public VatGroup? VatGroup { get; set; }

        [StringLength(10)]
        public string? GeneralGroupCode { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(20)]
        public string? VendorPostingGroup { get; set; }

        public VendorPostingGroup? VendorPostingGroupLookup { get; set; }

        public int? AddressID { get; set; }

        public Address? Address { get; set; }

        public int? Blocked { get; set; }
    }
}
