using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class VendorCardViewModel
    {
        public string? OriginalNo { get; set; }
        public int? AddressID { get; set; }

        [Required]
        public string No_ { get; set; } = "";

        public string? Name { get; set; }
        public string? RegisteredName { get; set; }
        public string? RegistrationNo { get; set; }
        public string? VATRegistrationNo { get; set; }
        public string? TaxRegistrationNo { get; set; }

        public string? PaymentTermsCode { get; set; }
        public string? PaymentMethodCode { get; set; }
        public string? CurrencyCode { get; set; }
        public string? LanguageCode { get; set; }
        public string? VATGroupCode { get; set; }
        public string? GeneralGroupCode { get; set; }
        public string? VendorPostingGroup { get; set; }
        public bool Blocked { get; set; }

        public string? AddressLine1 { get; set; }
        public string? AddressLine2 { get; set; }
        public string? PostCodeCode { get; set; }
        public string? City { get; set; }
        public string? CountryCode { get; set; }

        public string? PhoneNo { get; set; }
        public string? MobilePhoneNo { get; set; }
        public string? Email { get; set; }
        public string? InvoicingEmail { get; set; }
    }
}
