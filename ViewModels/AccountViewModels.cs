using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Zadejte přihlašovací jméno.")]
        [Display(Name = "Přihlašovací jméno")]
        public string UserName { get; set; } = "";

        [Required(ErrorMessage = "Zadejte heslo.")]
        [DataType(DataType.Password)]
        [Display(Name = "Heslo")]
        public string Password { get; set; } = "";

        [Display(Name = "Zůstat přihlášen")]
        public bool RememberMe { get; set; }

        public string? ReturnUrl { get; set; }
    }

    public class ChangePasswordViewModel
    {
        [Required(ErrorMessage = "Zadejte stávající heslo.")]
        [DataType(DataType.Password)]
        [Display(Name = "Stávající heslo")]
        public string CurrentPassword { get; set; } = "";

        [Required(ErrorMessage = "Zadejte nové heslo.")]
        [DataType(DataType.Password)]
        [Display(Name = "Nové heslo")]
        public string NewPassword { get; set; } = "";

        [Required(ErrorMessage = "Zopakujte nové heslo.")]
        [DataType(DataType.Password)]
        [Display(Name = "Nové heslo znovu")]
        [Compare(nameof(NewPassword), ErrorMessage = "Hesla se neshodují.")]
        public string ConfirmPassword { get; set; } = "";

        /// <summary>True when the user got here because their password was reset.</summary>
        public bool IsForced { get; set; }
    }
}
