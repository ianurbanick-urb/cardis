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
        public string? last_name { get; set; }

        [StringLength(100)]
        public string? first_name { get; set; }

        [StringLength(200)]
        public string? address_line_1 { get; set; }

        [StringLength(100)]
        public string? address_line_2 { get; set; }

        [StringLength(40)]
        public string? post_code { get; set; }

        public PostCode? PostCode { get; set; }

        [StringLength(100)]
        public string? city { get; set; }

        [StringLength(20)]
        public string? country_code { get; set; }

        public Country? Country { get; set; }

        [StringLength(200)]
        public string? email { get; set; }

        [StringLength(500)]
        public string? invoicing_email { get; set; }

        [StringLength(60)]
        public string? mobile_phone_no { get; set; }

        [StringLength(60)]
        public string? phone_no { get; set; }

        public DateOnly? date_of_update { get; set; }
        public TimeOnly? time_of_update { get; set; }

        [StringLength(100)]
        public string? updated_by_user_id { get; set; }

        public Guid TenantId { get; set; }
        public Guid? BranchId { get; set; }
    }
}