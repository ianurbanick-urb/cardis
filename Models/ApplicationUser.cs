using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// The sign-in account. Identity owns the login and the password hash; what the user may
    /// do is in the CARDIS tables (User_Role, Role_Permission, User_Permission), not in
    /// Identity roles.
    /// </summary>
    [Table("AspNetUsers")]
    public class ApplicationUser : IdentityUser
    {
        [StringLength(100)]
        public string? Full_Name { get; set; }

        /// <summary>The branch the user works for; limits which locations can be assigned.</summary>
        public Guid? Branch_ID { get; set; }

        [StringLength(20)]
        public string? Salesperson_Code { get; set; }

        /// <summary>A blocked account keeps its history but cannot sign in.</summary>
        public bool Is_Active { get; set; } = true;

        /// <summary>Set by a password reset; the user is sent to the change-password page.</summary>
        public bool Must_Change_Password { get; set; }

        public string DisplayName => string.IsNullOrWhiteSpace(Full_Name) ? UserName ?? "" : Full_Name;
    }
}
