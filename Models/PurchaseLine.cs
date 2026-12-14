using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CARDIS.Models
{
    [Table("Purchase_Line")]
    public class PurchaseLine
    {
        [StringLength(50)]
        public string Document_Type { get; set; } = "";

        [StringLength(20)]
        public string? Buy_from_Vendor_No { get; set; }

        [StringLength(20)]
        public string Document_No { get; set; } = "";

        public int Line_No { get; set; }

        public PurchaseHeader? PurchaseHeader { get; set; }

        [StringLength(50)]
        public string? Type { get; set; }

        [StringLength(20)]
        public string? No_ { get; set; }

        [StringLength(10)]
        public string? Location_Code { get; set; }

        [StringLength(50)]
        public string? Description { get; set; }

        [StringLength(50)]
        public string? Description_2 { get; set; }

        [StringLength(10)]
        public string? Unit_of_Measure { get; set; }

        public decimal? Quantity { get; set; }
        public decimal? Qty_to_Invoice { get; set; }
        public decimal? Qty_to_Receive { get; set; }

        /// <summary>Copied from the header when the line is created; editable per line.</summary>
        public DateOnly? Expected_Receipt_Date { get; set; }
        public decimal? Direct_Unit_Cost { get; set; }
        public decimal? VAT_Percent { get; set; }
        public decimal? Quantity_Disc_Percent { get; set; }
        public decimal? Line_Discount_Percent { get; set; }
        public decimal? Line_Discount_Amount { get; set; }
        public decimal? Amount { get; set; }
        public decimal? Amount_Including_VAT { get; set; }
        public decimal? Unit_Price_LCY { get; set; }
        public decimal? Gross_Weight { get; set; }
        public decimal? Net_Weight { get; set; }
        public decimal? Units_per_Parcel { get; set; }
        public decimal? Unit_Volume { get; set; }
        public decimal? Indirect_Cost_Percent { get; set; }
        public decimal? Outstanding_Amount { get; set; }
        public decimal? Qty_Rcd_Not_Invoiced { get; set; }
        public decimal? Amt_Rcd_Not_Invoiced { get; set; }
        public decimal? Quantity_Received { get; set; }
        public decimal? Quantity_Invoiced { get; set; }

        [StringLength(20)]
        public string? Receipt_No { get; set; }

        public int? Receipt_Line_No { get; set; }
        public decimal? Profit_Percent { get; set; }
        public decimal? Inv_Discount_Amount { get; set; }

        [StringLength(20)]
        public string? Vendor_Item_No { get; set; }

        public bool? Drop_Shipment { get; set; }

        [StringLength(10)]
        public string? Grn_Grup { get; set; }

        [StringLength(10)]
        public string? Transaction_Type { get; set; }

        [StringLength(10)]
        public string? Transport_Method { get; set; }

        public int? Attached_to_Line_No { get; set; }

        [StringLength(10)]
        public string? Transaction_Specification { get; set; }

        [StringLength(20)]
        public string? Tax_Area_Code { get; set; }

        public bool? Tax_Liable { get; set; }

        [StringLength(10)]
        public string? Tax_Group_Code { get; set; }

        [StringLength(10)]
        public string? VAT_Prod_Posting_Group { get; set; }

        [StringLength(10)]
        public string? Currency_Code { get; set; }

        /// <summary>
        /// How much of this order line's outstanding quantity is already promised to sales
        /// order lines - the sum of the open Reservation_Entry rows naming it as supply.
        /// Always recomputed from those rows, never incremented.
        /// </summary>
        public decimal Reserved_Quantity { get; set; }

        [StringLength(50)]
        public string? Reserve { get; set; }

        public decimal? VAT_Base_Amount { get; set; }
        public decimal? Unit_Cost { get; set; }

        [StringLength(20)]
        public string? Book_No { get; set; }

        [StringLength(20)]
        public string? Prod_Order_No { get; set; }

        [StringLength(20)]
        public string? Bin_Code { get; set; }

        public decimal? Qty_per_Unit_of_Measure { get; set; }

        [StringLength(10)]
        public string? Unit_of_Measure_Code { get; set; }

        [StringLength(50)]
        public string? Order_Type { get; set; }

        [StringLength(50)]
        public string? Item_Type { get; set; }

        [StringLength(20)]
        public string? VIN { get; set; }

        [StringLength(50)]
        public string? Vehicle_Status { get; set; }

        [StringLength(10)]
        public string? Book_No_Series { get; set; }

        [StringLength(10)]
        public string? Item_Group_Code { get; set; }

        [StringLength(10)]
        public string? Shelf_Bin_No { get; set; }

        [StringLength(20)]
        public string? Purch_Order_No { get; set; }

        public int? Order_Line_No { get; set; }

        [StringLength(50)]
        public string? Additional_Item { get; set; }

        [StringLength(10)]
        public string? Purch_Order_Type { get; set; }

        [StringLength(20)]
        public string? Supply_VIN { get; set; }

        [StringLength(20)]
        public string? Engine_No { get; set; }

        [StringLength(20)]
        public string? Transmission_Type_Code { get; set; }

        public DateOnly? Prod_Year { get; set; }

        [StringLength(11)]
        public string? License_No { get; set; }

        [StringLength(20)]
        public string? Product_Group_Code { get; set; }

        public ProductGroup? ProductGroup { get; set; }
    }
}
