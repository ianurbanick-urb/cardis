using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Address")]
    public class Address
    {
        [Key]
        public int ID { get; set; }

        [StringLength(200)]
        public string? LastName { get; set; }

        [StringLength(100)]
        public string? FirstName { get; set; }

        [StringLength(200)]
        public string? AddressLine1 { get; set; }

        [StringLength(100)]
        public string? AddressLine2 { get; set; }

        [StringLength(40)]
        public string? PostCodeCode { get; set; }

        public PostCode? PostCode { get; set; }

        [StringLength(100)]
        public string? City { get; set; }

        [StringLength(20)]
        public string? CountryCode { get; set; }

        public Country? Country { get; set; }

        [StringLength(200)]
        public string? Email { get; set; }

        [StringLength(500)]
        public string? InvoicingEmail { get; set; }

        [StringLength(60)]
        public string? MobilePhoneNo { get; set; }

        [StringLength(60)]
        public string? PhoneNo { get; set; }

        public DateOnly? DateOfUpdate { get; set; }
        public TimeOnly? TimeOfUpdate { get; set; }

        [StringLength(100)]
        public string? UpdatedByUserID { get; set; }

        public Guid TenantID { get; set; }
        public Guid? BranchID { get; set; }
    }
}
