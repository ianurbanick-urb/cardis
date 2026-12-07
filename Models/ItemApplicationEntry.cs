using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Item_Application_Entry")]
    public class ItemApplicationEntry
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Entry_No { get; set; }

        public int Inbound_Entry_No { get; set; }

        public ItemLedgerEntry? InboundItemLedgerEntry { get; set; }

        public int Outbound_Entry_No { get; set; }

        public ItemLedgerEntry? OutboundItemLedgerEntry { get; set; }

        public decimal Quantity { get; set; }

        public decimal Cost_Amount { get; set; }
    }
}
