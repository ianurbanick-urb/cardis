using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("VAT_Posting_Setup")]
    public class VATPostingSetup
    {
        [StringLength(20)]
        public string Tax_Territory_Code { get; set; } = "";

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(20)]
        public string Product_VAT_Group_Code { get; set; } = "";

        public VatGroup? ProductVatGroup { get; set; }

        public decimal VAT_Percent { get; set; }

        [StringLength(20)]
        public string? Sales_VAT_Account { get; set; }

        public ChartOfAccounts? SalesVATAccount { get; set; }

        [StringLength(20)]
        public string? Purchase_VAT_Account { get; set; }

        public ChartOfAccounts? PurchaseVATAccount { get; set; }
    }
}
