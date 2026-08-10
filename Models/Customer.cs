using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Customer")]
    public class Customer
    {
        [Key]
        public Guid CustomerID { get; set; }

        public Guid TenantID { get; set; }
        public Guid? BranchID { get; set; }

        [Required]
        [StringLength(40)]
        public string CustomerNo { get; set; } = "";

        [StringLength(20)]
        public string? CustomerTypeCode { get; set; }

        public CustomerType? CustomerType { get; set; }

        [StringLength(20)]
        public string? TitleCode { get; set; }

        public Title? Title { get; set; }

        [Required]
        [StringLength(300)]
        public string Name { get; set; } = "";

        [StringLength(100)]
        public string? Name2 { get; set; }

        [StringLength(500)]
        public string? RegisteredName { get; set; }

        [StringLength(40)]
        public string? RegistrationNo { get; set; }

        [StringLength(40)]
        public string? VATRegistrationNo { get; set; }

        [StringLength(40)]
        public string? TaxRegistrationNo { get; set; }

        [StringLength(40)]
        public string? ServiceAdvisorNo { get; set; }

        [StringLength(20)]
        public string? SalespersonCode { get; set; }

        public Salesperson? Salesperson { get; set; }

        public decimal? BudgetedAmount { get; set; }
        public decimal? CreditLimitLCY { get; set; }

        [StringLength(20)]
        public string? CustomerPostingGroup { get; set; }

        public CustomerPostingGroup? CustomerPostingGroupLookup { get; set; }

        [StringLength(20)]
        public string? CustomerPriceGroup { get; set; }

        [StringLength(10)]
        public string? GeneralGroupCode { get; set; }

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(10)]
        public string? VATGroupCode { get; set; }

        public VatGroup? VatGroup { get; set; }

        [StringLength(40)]
        public string? CustomerDiscGroup { get; set; }

        [StringLength(20)]
        public string? LanguageCode { get; set; }

        public Language? Language { get; set; }

        [StringLength(20)]
        public string? CurrencyCode { get; set; }

        [StringLength(20)]
        public string? PaymentTermsCode { get; set; }

        public PaymentTerm? PaymentTerm { get; set; }

        [StringLength(20)]
        public string? PaymentMethodCode { get; set; }

        public PaymentMethod? PaymentMethod { get; set; }

        [StringLength(20)]
        public string? ShipmentMethodCode { get; set; }

        [StringLength(40)]
        public string? InvoiceDiscCode { get; set; }

        public decimal? InvDiscountsLCY { get; set; }

        public bool Comment { get; set; }
        public int Blocked { get; set; }
        public bool CombineShipments { get; set; }
        public bool CombineInvoice { get; set; }

        [StringLength(20)]
        public string? ReminderTermsCode { get; set; }

        [StringLength(40)]
        public string? PrimaryContactNo { get; set; }

        [StringLength(20)]
        public string? LetterSalutationCode { get; set; }

        [StringLength(20)]
        public string? LaborPriceGroup { get; set; }

        [StringLength(20)]
        public string? ExtServicePriceGroup { get; set; }

        [StringLength(20)]
        public string? VehicleSalesPriceGroup { get; set; }

        [StringLength(20)]
        public string? ItemSalesPriceGroup { get; set; }

        public DateOnly? LastDateModified { get; set; }
        public DateOnly? DateOfUpdate { get; set; }
        public TimeOnly? TimeOfUpdate { get; set; }

        [StringLength(100)]
        public string? UpdatedByUserID { get; set; }

        public int? address_id { get; set; }

        public Address? Address { get; set; }
    }
}