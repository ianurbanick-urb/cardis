using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Item")]
    public class Item
    {
        [Key]
        [StringLength(20)]
        public string Code { get; set; } = "";

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(20)]
        public string? Product_Group { get; set; }

        public ProductGroup? ProductGroup { get; set; }

        [StringLength(10)]
        public string? VAT_Group { get; set; }

        public VatGroup? VatGroup { get; set; }

        /// <summary>What it is sold for, before any customer-specific rule.</summary>
        public decimal? Unit_Price { get; set; }

        public decimal? Unit_Cost { get; set; }

        /// <summary>The manufacturer's recommended retail price.</summary>
        public decimal? List_Price { get; set; }

        [StringLength(20)]
        public string? Make_Code { get; set; }

        /// <summary>Which band of the make's parts this one is priced in.</summary>
        [StringLength(10)]
        public string? Item_Group { get; set; }

        [StringLength(10)]
        public string? Base_Unit_of_Measure { get; set; }

        [StringLength(20)]
        public string? Item_Type { get; set; }

        /// <summary>
        /// Who this part is usually bought from. The manufacturer's catalogue carries it, so
        /// a part created from master arrives with it filled in; it is what the requirement
        /// worksheet suggests before anybody has bought the part even once.
        /// </summary>
        [StringLength(20)]
        public string? Vendor_No { get; set; }

        /// <summary>Spare parts, accessories, oils, tyres - coarser than the product group.</summary>
        [StringLength(20)]
        public string? Item_Category { get; set; }

        public bool? Blocked { get; set; }

        /// <summary>
        /// True for an item the application created out of a manufacturer's catalogue row,
        /// rather than one somebody wrote by hand.
        /// </summary>
        public bool Created_From_Master { get; set; }
    }
}
