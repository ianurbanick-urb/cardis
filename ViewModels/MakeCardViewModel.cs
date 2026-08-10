using System.ComponentModel.DataAnnotations;

namespace CARDIS.ViewModels
{
    public class MakeCardViewModel
    {
        public string? OriginalCode { get; set; }

        [Required]
        public string Code { get; set; } = "";

        public string? Description { get; set; }
        public string? Warranty { get; set; }
        public string? Serv_Contract { get; set; }
    }
}
