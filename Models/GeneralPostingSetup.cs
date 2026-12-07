using System.ComponentModel.DataAnnotations.Schema;
using System.ComponentModel.DataAnnotations;

namespace CARDIS.Models
{
    [Table("General_Posting_Setup")]
    public class GeneralPostingSetup
    {
        [StringLength(20)]
        public string General_Group_Code { get; set; } = "";

        public GeneralGroup? GeneralGroup { get; set; }

        [StringLength(20)]
        public string Product_Group_Code { get; set; } = "";

        public ProductGroup? ProductGroup { get; set; }

        [StringLength(20)]
        public string? Sales_Account { get; set; }

        public ChartOfAccounts? SalesAccount { get; set; }

        [StringLength(20)]
        public string? Sales_Credit_Memo_Account { get; set; }

        public ChartOfAccounts? SalesCreditMemoAccount { get; set; }

        [StringLength(20)]
        public string? COGS_Account { get; set; }

        public ChartOfAccounts? COGSAccount { get; set; }

        [StringLength(20)]
        public string? Inventory_Account { get; set; }

        public ChartOfAccounts? InventoryAccount { get; set; }

        [StringLength(20)]
        public string? Purchase_Account { get; set; }

        public ChartOfAccounts? PurchaseAccount { get; set; }

        [StringLength(20)]
        public string? Rounding_Account { get; set; }

        public ChartOfAccounts? RoundingAccount { get; set; }
    }
}
