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

        /// <summary>Line of the document named by Document_No (the receipt line, for a receipt).</summary>
        public int? Document_Line_No { get; set; }

        /// <summary>
        /// Set on an inbound layer created by a goods receipt. The purchase invoice looks the
        /// layer up by Receipt_No + Document_Line_No when the vendor bills a different price
        /// than the receipt was valued at.
        /// </summary>
        [StringLength(20)]
        public string? Receipt_No { get; set; }

        public DateOnly Posting_Date { get; set; }

        public decimal Quantity { get; set; }
        public decimal Cost_Amount { get; set; }
        public decimal Unit_Cost { get; set; }
        public decimal Remaining_Quantity { get; set; }

        public bool Is_Open { get; set; }

        /// <summary>
        /// How much of <see cref="Remaining_Quantity"/> is promised to document lines -
        /// the sum of the open Reservation_Entry rows pointing at this layer. Always
        /// recomputed from those rows, never incremented, so a half-finished transaction
        /// cannot leave it drifting.
        /// </summary>
        public decimal Reserved_Quantity { get; set; }

        /// <summary>The branch the document belongs to - the code, e.g. PRAHA.</summary>
        [StringLength(10)]
        public string? Branch_ID { get; set; }
    }
}
