using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class VendorCardViewModel
    {
        public string? OriginalNo { get; set; }
        public int? address_id { get; set; }

        [Required]
        public string No { get; set; } = "";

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
        public bool Blocked { get; set; }

        public string? address_line_1 { get; set; }
        public string? address_line_2 { get; set; }
        public string? post_code { get; set; }
        public string? city { get; set; }
        public string? country_code { get; set; }

        public string? phone_no { get; set; }
        public string? mobile_phone_no { get; set; }
        public string? email { get; set; }
        public string? invoicing_email { get; set; }
    }
}
