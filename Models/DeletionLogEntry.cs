using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    /// <summary>
    /// One deletion: a card, a document or a single line, and who let it go. There are no
    /// foreign keys in this database, so nothing else remembers a record that is gone - this
    /// table is the only place the fact survives.
    ///
    /// Lines deleted together with their document are one row, not one per line: what the
    /// user did was delete a document, and the line count says how much went with it.
    /// </summary>
    [Table("Deletion_Log")]
    public class DeletionLogEntry
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public int Id { get; set; }

        /// <summary>What kind of record it was - see <see cref="CARDIS.Services.DeletionEntities"/>.</summary>
        [StringLength(30)]
        public string Entity_Type { get; set; } = "";

        /// <summary>How it was identified: a number, a code, a VIN, or document/line.</summary>
        [StringLength(60)]
        public string Entity_Key { get; set; } = "";

        /// <summary>Enough of the record to recognise it afterwards.</summary>
        [StringLength(200)]
        public string? Description { get; set; }

        [StringLength(50)]
        public string? Deleted_By { get; set; }

        public DateTime Deleted_Date { get; set; }
    }
}
