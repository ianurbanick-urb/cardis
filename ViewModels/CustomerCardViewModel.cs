using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class CustomerCardViewModel
    {
        public Guid CustomerID { get; set; }
        public int? AddressID { get; set; }

        /// <summary>
        /// Nullable, and so not implicitly required: the number is the series' to give, not
        /// the user's to type, and on a card that has not been saved yet there is none. A
        /// non-nullable string here is an implicit [Required] under &lt;Nullable&gt;enable,
        /// which would refuse the blank new card without saying why - the field is readonly,
        /// so there is nowhere for the message to appear.
        /// </summary>
        public string? CustomerNo { get; set; }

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

        /// <summary>Which price band this customer's document lines are priced in.</summary>
        public string? ItemSalesPriceGroup { get; set; }
        public string? GeneralGroupCode { get; set; }
        public string? VATGroupCode { get; set; }
        public string? PaymentTermsCode { get; set; }
        public string? PaymentMethodCode { get; set; }
        public string? CurrencyCode { get; set; }
        public string? SalespersonCode { get; set; }
        public string? LanguageCode { get; set; }

        /// <summary>
        /// Retiring a customer instead of deleting one. On the card because the deletion
        /// guard offers it as the substitute when the customer is used somewhere.
        /// </summary>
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
        /// True while the card is a blank form that has never been saved. The record is
        /// created by the first save, not by opening the form, so a number is taken out of
        /// the series only once there is a customer to carry it - abandoning the form
        /// leaves no gap.
        /// </summary>
        public bool IsNew { get; set; }

        /// <summary>
        /// The document that sent the user here, and the field on it to fill in on the way
        /// back. Both empty on an ordinary visit from the customer list.
        /// </summary>
        public string? ReturnUrl { get; set; }

        public string? ReturnField { get; set; }
    }
}
