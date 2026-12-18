using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// The one company record - name, address, tax numbers, contact, bank - every printed
    /// document reads from <see cref="Services.ICompanyInfoService"/> instead of the database
    /// directly. There is exactly one row, keyed the way Business Central keys a singleton
    /// table: Primary_Key is always "".
    /// </summary>
    [Table("Company_Information")]
    public class CompanyInformation
    {
        [Key]
        [StringLength(10)]
        public string Primary_Key { get; set; } = "";

        [StringLength(100)]
        public string? Name { get; set; }

        [StringLength(100)]
        public string? Name_2 { get; set; }

        [StringLength(200)]
        public string? Address { get; set; }

        [StringLength(100)]
        public string? Address_2 { get; set; }

        [StringLength(20)]
        public string? Post_Code { get; set; }

        [StringLength(100)]
        public string? City { get; set; }

        /// <summary>No foreign key on purpose - a card should save what is typed even when the Country table does not have it.</summary>
        [StringLength(10)]
        public string? Country_Code { get; set; }

        /// <summary>IČ.</summary>
        [StringLength(20)]
        public string? Registration_No { get; set; }

        /// <summary>DIČ.</summary>
        [StringLength(20)]
        public string? VAT_Registration_No { get; set; }

        [StringLength(30)]
        public string? Phone_No { get; set; }

        [StringLength(100)]
        public string? Email { get; set; }

        [StringLength(200)]
        public string? Home_Page { get; set; }

        [StringLength(100)]
        public string? Bank_Name { get; set; }

        /// <summary>IBAN, typically - but this is a label field, not validated as one.</summary>
        [StringLength(50)]
        public string? Bank_Account_No { get; set; }

        [StringLength(20)]
        public string? Swift_Code { get; set; }

        /// <summary>E.g. "Zapsaná v OR vedeném MS v Praze, oddíl C, vložka 12345".</summary>
        [StringLength(200)]
        public string? Registry_Note { get; set; }

        /// <summary>
        /// A path under wwwroot (e.g. "uploads/logo.png"), not the image itself - simple
        /// enough to also work for an eventual HTML-to-PDF conversion (an &lt;img src&gt;
        /// resolves the same way either side), with no upload endpoint of its own yet.
        /// </summary>
        [StringLength(260)]
        public string? Logo_Path { get; set; }
    }
}
