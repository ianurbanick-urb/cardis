using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class UserListItemViewModel
    {
        public string Id { get; set; } = "";
        public string UserName { get; set; } = "";
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public bool IsActive { get; set; }
        public bool IsLockedOut { get; set; }
        public bool MustChangePassword { get; set; }
        public List<string> RoleCodes { get; set; } = new();
        public List<string> LocationCodes { get; set; } = new();
    }

    public class UserCardViewModel
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Zadejte přihlašovací jméno.")]
        [StringLength(50)]
        [Display(Name = "Přihlašovací jméno")]
        public string UserName { get; set; } = "";

        [StringLength(100)]
        [Display(Name = "Jméno")]
        public string? FullName { get; set; }

        [EmailAddress(ErrorMessage = "Neplatná e-mailová adresa.")]
        [StringLength(256)]
        [Display(Name = "E-mail")]
        public string? Email { get; set; }

        [Display(Name = "Aktivní")]
        public bool IsActive { get; set; } = true;

        [Display(Name = "Pobočka")]
        public Guid? BranchId { get; set; }

        [StringLength(20)]
        [Display(Name = "Kód prodejce")]
        public string? SalespersonCode { get; set; }

        public bool MustChangePassword { get; set; }
        public bool IsLockedOut { get; set; }

        /// <summary>The roles ticked on the card.</summary>
        public List<string> SelectedRoles { get; set; } = new();

        /// <summary>The locations ticked on the card, and which one of them is the default.</summary>
        public List<string> SelectedLocations { get; set; } = new();

        [Display(Name = "Výchozí lokace")]
        public string? DefaultLocationCode { get; set; }

        /// <summary>Per-user exceptions: "Permission.Code" with Grant or Deny.</summary>
        public List<string> GrantedPermissions { get; set; } = new();
        public List<string> DeniedPermissions { get; set; } = new();

        // Lookup data for drawing the card.
        public List<RoleChoiceViewModel> AllRoles { get; set; } = new();
        public List<LocationChoiceViewModel> AllLocations { get; set; } = new();
        public List<BranchChoiceViewModel> AllBranches { get; set; } = new();
        public List<PermissionChoiceViewModel> AllPermissions { get; set; } = new();

        public bool IsNew => string.IsNullOrEmpty(Id);
    }

    public class RoleChoiceViewModel
    {
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
    }

    public class LocationChoiceViewModel
    {
        public string Code { get; set; } = "";
        public string? Description { get; set; }
        public Guid BranchId { get; set; }
    }

    public class BranchChoiceViewModel
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = "";
    }

    public class PermissionChoiceViewModel
    {
        public string Code { get; set; } = "";
        public string? Area { get; set; }
        public string? Description { get; set; }

        /// <summary>True when one of the user's roles already grants it.</summary>
        public bool FromRole { get; set; }
    }
}
