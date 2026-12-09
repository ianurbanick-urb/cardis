namespace CARDIS.ViewModels
{
    /// <summary>
    /// The "Účtovat" dialog of a sales order: what to do with it, and - when goods are going
    /// out - how much of each line to ship.
    /// </summary>
    public class SalesPostOrderViewModel
    {
        public const string ModeShip = "ship";
        public const string ModeInvoice = "invoice";
        public const string ModeShipAndInvoice = "shipinvoice";

        public string Order_No { get; set; } = "";
        public string? Customer_No { get; set; }
        public string? Sell_to_Customer_Name { get; set; }
        public string? Location_Code { get; set; }
        public string? Status { get; set; }

        public DateOnly Posting_Date { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        /// <summary>Which of the three choices is pre-selected.</summary>
        public string Mode { get; set; } = ModeShip;

        public bool CanShip { get; set; }
        public bool CanInvoice { get; set; }

        /// <summary>Item lines the shipment flow handles.</summary>
        public List<SalesShipLineViewModel> Lines { get; set; } = new();

        /// <summary>
        /// Account, Labor and Vehicle lines - never shipped, they go straight onto the
        /// invoice. Listed so the dialog is honest about what the invoice will contain.
        /// </summary>
        public List<SalesDirectLineViewModel> DirectLines { get; set; } = new();

        /// <summary>Shipped but not yet billed, across every shipment of this order.</summary>
        public decimal ShippedNotInvoiced { get; set; }

        public bool HasAnythingToShip => Lines.Any(l => l.Outstanding > 0m);

        public bool HasAnythingToInvoice => ShippedNotInvoiced > 0m || DirectLines.Count > 0;
    }

    public class SalesShipLineViewModel
    {
        public int Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Description { get; set; }
        public string? Location_Code { get; set; }
        public string? Unit_of_Measure { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? Quantity_Shipped { get; set; }
        public decimal Outstanding { get; set; }

        /// <summary>What the location physically has - the shipment cannot exceed it.</summary>
        public decimal Available { get; set; }

        /// <summary>Pre-filled with the outstanding quantity, capped by the stock there.</summary>
        public decimal Qty_to_Ship { get; set; }

        /// <summary>The location holds less than the line still owes.</summary>
        public bool IsShort => Available < Outstanding;
    }

    public class SalesDirectLineViewModel
    {
        public int Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Description { get; set; }
        public decimal? Quantity { get; set; }
        public decimal? Quantity_Invoiced { get; set; }
        public decimal Outstanding { get; set; }
    }

    /// <summary>One sales order waiting for goods to go out, on the "Výdej zboží" page.</summary>
    public class GoodsShipmentRowViewModel
    {
        public string Order_No { get; set; } = "";
        public string? Customer_No { get; set; }
        public string? Sell_to_Customer_Name { get; set; }
        public string? Status { get; set; }
        public string? Location_Code { get; set; }
        public int Line_Count { get; set; }
        public decimal Outstanding_Quantity { get; set; }
        public DateOnly? Promised_Delivery_Date { get; set; }
    }

    /// <summary>
    /// The "Načíst řádky výdejů" picker for a sales invoice: this customer's shipped-but-
    /// unbilled lines.
    /// </summary>
    public class SalesInvoiceShipmentLinesViewModel
    {
        public string Invoice_No { get; set; } = "";
        public string? Customer_No { get; set; }
        public string? Sell_to_Customer_Name { get; set; }

        public List<SalesOpenShipmentLineViewModel> ShipmentLines { get; set; } = new();
    }

    public class SalesOpenShipmentLineViewModel
    {
        public string Shipment_No { get; set; } = "";
        public int Line_No { get; set; }
        public DateOnly? Posting_Date { get; set; }
        public string? Order_No { get; set; }
        public int? Order_Line_No { get; set; }
        public string? Type { get; set; }
        public string? No_ { get; set; }
        public string? Description { get; set; }
        public string? Unit_of_Measure { get; set; }
        public string? Location_Code { get; set; }
        public decimal Quantity { get; set; }
        public decimal Quantity_Invoiced { get; set; }
        public decimal Open_Quantity { get; set; }

        /// <summary>The price from the order line; the user may overwrite it on the form.</summary>
        public decimal? Unit_Price { get; set; }
    }
}
