using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class CustomerCardViewModel
    {
        public Guid CustomerID { get; set; }
        public int? address_id { get; set; }

        public string CustomerNo { get; set; } = "";

        [Required]
        public string Name { get; set; } = "";

        public string? Name2 { get; set; }
        public string? RegisteredName { get; set; }
        public string? RegistrationNo { get; set; }
        public string? VATRegistrationNo { get; set; }
        public string? CustomerTypeCode { get; set; }
        public string? TitleCode { get; set; }

        public string? CustomerPostingGroup { get; set; }
        public string? CustomerPriceGroup { get; set; }
        public string? GeneralGroupCode { get; set; }
        public string? VATGroupCode { get; set; }
        public string? PaymentTermsCode { get; set; }
        public string? PaymentMethodCode { get; set; }
        public string? CurrencyCode { get; set; }
        public string? SalespersonCode { get; set; }
        public string? LanguageCode { get; set; }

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