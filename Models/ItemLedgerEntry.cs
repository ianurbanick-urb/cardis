using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Item_Ledger_Entry")]
    public class ItemLedgerEntry
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Entry_No { get; set; }

        [StringLength(20)]
        public string Entry_Type { get; set; } = "";

        [StringLength(20)]
        public string Item_No { get; set; } = "";

        public Item? Item { get; set; }

        [StringLength(20)]
        public string Location_Code { get; set; } = "";

        public Location? Location { get; set; }

        [StringLength(20)]
        public string Document_No { get; set; } = "";

        public DateOnly Posting_Date { get; set; }

        public decimal Quantity { get; set; }
        public decimal Cost_Amount { get; set; }
        public decimal Unit_Cost { get; set; }
        public decimal Remaining_Quantity { get; set; }

        public bool Is_Open { get; set; }
    }
}
