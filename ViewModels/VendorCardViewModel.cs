using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class VendorCardViewModel
    {
        public string? OriginalNo { get; set; }
        public int? AddressID { get; set; }

        /// <summary>
        /// Nullable, and so not implicitly required: left blank, the series hands one out
        /// at the first save; typed in, it stands - which is how a vendor is made at a
        /// branch with no series set up, and the card says so when the series cannot help.
        /// A non-nullable string here is an implicit [Required] under &lt;Nullable&gt;enable.
        /// </summary>
        public string? No_ { get; set; }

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

        /// <summary>
        /// True while the card is a blank form that has never been saved - see the same
        /// flag on the customer card. The number comes with the first save.
        /// </summary>
        public bool IsNew { get; set; }

        /// <summary>The document that sent the user here, and the field to fill in back there.</summary>
        public string? ReturnUrl { get; set; }

        public string? ReturnField { get; set; }
    }
}
