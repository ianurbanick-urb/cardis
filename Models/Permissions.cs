namespace CARDIS.Models
{
    /// <summary>
    /// The permission codes the code refers to by name. The catalogue itself lives in the
    /// Permission table (seeded by migration 016); these constants only keep the strings
    /// used in [HasPermission] attributes and views from being typed twice.
    /// </summary>
    public static class Permissions
    {
        public const string SalesQuoteView = "Sales.Quote.View";
        public const string SalesQuoteEdit = "Sales.Quote.Edit";
        public const string SalesQuoteDelete = "Sales.Quote.Delete";
        public const string SalesOrderView = "Sales.Order.View";
        public const string SalesOrderEdit = "Sales.Order.Edit";
        public const string SalesOrderPost = "Sales.Order.Post";
        public const string SalesOrderDelete = "Sales.Order.Delete";

        /// <summary>
        /// Promising stock to a customer, and letting go of that promise. Two codes, not one:
        /// cancelling hands the goods to whoever asks next, which is a different decision from
        /// making the promise in the first place.
        /// </summary>
        public const string SalesOrderReserve = "Sales.Order.Reserve";
        public const string SalesOrderCancelReservation = "Sales.Order.CancelReservation";
        public const string SalesInvoiceView = "Sales.Invoice.View";
        public const string SalesInvoiceEdit = "Sales.Invoice.Edit";
        public const string SalesInvoicePost = "Sales.Invoice.Post";
        public const string SalesInvoiceDelete = "Sales.Invoice.Delete";
        /// <summary>Shipping goods out is its own right, not part of invoicing.</summary>
        public const string SalesShipmentPost = "Sales.Shipment.Post";

        public const string SalesCreditMemoView = "Sales.CreditMemo.View";
        public const string SalesCreditMemoEdit = "Sales.CreditMemo.Edit";
        public const string SalesCreditMemoPost = "Sales.CreditMemo.Post";
        public const string SalesCreditMemoDelete = "Sales.CreditMemo.Delete";

        public const string PurchaseQuoteView = "Purchase.Quote.View";
        public const string PurchaseQuoteEdit = "Purchase.Quote.Edit";
        public const string PurchaseQuoteDelete = "Purchase.Quote.Delete";
        public const string PurchaseOrderView = "Purchase.Order.View";
        public const string PurchaseOrderEdit = "Purchase.Order.Edit";
        public const string PurchaseOrderDelete = "Purchase.Order.Delete";
        public const string PurchaseWorksheetView = "Purchase.Worksheet.View";
        public const string PurchaseWorksheetEdit = "Purchase.Worksheet.Edit";
        public const string PurchaseWorksheetProcess = "Purchase.Worksheet.Process";
        public const string PurchaseReceiptView = "Purchase.Receipt.View";
        public const string PurchaseReceiptPost = "Purchase.Receipt.Post";
        public const string PurchaseInvoiceView = "Purchase.Invoice.View";
        public const string PurchaseInvoiceEdit = "Purchase.Invoice.Edit";
        public const string PurchaseInvoicePost = "Purchase.Invoice.Post";
        public const string PurchaseInvoiceDelete = "Purchase.Invoice.Delete";
        public const string PurchaseCreditMemoView = "Purchase.CreditMemo.View";
        public const string PurchaseCreditMemoEdit = "Purchase.CreditMemo.Edit";
        public const string PurchaseCreditMemoPost = "Purchase.CreditMemo.Post";
        public const string PurchaseCreditMemoDelete = "Purchase.CreditMemo.Delete";

        public const string ServiceQuoteView = "Service.Quote.View";
        public const string ServiceQuoteEdit = "Service.Quote.Edit";
        public const string ServiceQuoteDelete = "Service.Quote.Delete";
        public const string ServiceOrderView = "Service.Order.View";
        public const string ServiceOrderEdit = "Service.Order.Edit";
        public const string ServiceOrderDelete = "Service.Order.Delete";
        public const string ServiceInvoiceView = "Service.Invoice.View";
        public const string ServiceInvoiceEdit = "Service.Invoice.Edit";
        public const string ServiceInvoicePost = "Service.Invoice.Post";
        public const string ServiceInvoiceDelete = "Service.Invoice.Delete";
        public const string ServiceCreditMemoView = "Service.CreditMemo.View";
        public const string ServiceCreditMemoEdit = "Service.CreditMemo.Edit";
        public const string ServiceCreditMemoPost = "Service.CreditMemo.Post";
        public const string ServiceCreditMemoDelete = "Service.CreditMemo.Delete";

        public const string VehiclesView = "Vehicles.View";
        public const string VehiclesEdit = "Vehicles.Edit";
        public const string VehiclesDelete = "Vehicles.Delete";
        public const string VehiclePurchasePost = "Vehicles.Purchase.Post";
        public const string VehicleSalePost = "Vehicles.Sale.Post";

        public const string CustomersView = "Customers.View";
        public const string CustomersEdit = "Customers.Edit";
        public const string CustomersDelete = "Customers.Delete";
        public const string VendorsView = "Vendors.View";
        public const string VendorsEdit = "Vendors.Edit";
        public const string VendorsDelete = "Vendors.Delete";

        public const string InventoryView = "Inventory.View";

        /// <summary>Seeing what is promised to whom - the reservation overview.</summary>
        public const string InventoryReservationView = "Inventory.Reservation.View";

        /// <summary>The manufacturer's parts catalogue, the source stock items come from.</summary>
        public const string ItemMasterView = "Master.ItemMaster.View";
        public const string ItemMasterEdit = "Master.ItemMaster.Edit";

        /// <summary>The stock item card, and the two ways its prices get recalculated.</summary>
        public const string ItemView = "Master.Item.View";
        public const string ItemEdit = "Master.Item.Edit";
        public const string ItemDelete = "Master.Item.Delete";
        public const string PricingRecalcItem = "Pricing.Recalc.Item";

        /// <summary>Putting a catalogue part into the dealer's own stock list.</summary>
        public const string ItemCreateFromMaster = "Item.CreateFromMaster";
        public const string PricingRecalcMake = "Pricing.Recalc.Make";

        public const string SetupView = "Setup.View";
        public const string SetupCompanyView = "Setup.Company.View";
        public const string SetupCompanyEdit = "Setup.Company.Edit";
        public const string SetupGeneralView = "Setup.General.View";
        public const string SetupGeneralEdit = "Setup.General.Edit";
        public const string SetupInventoryView = "Setup.Inventory.View";
        public const string SetupInventoryEdit = "Setup.Inventory.Edit";
        public const string SetupPricingView = "Setup.Pricing.View";
        public const string SetupPricingEdit = "Setup.Pricing.Edit";

        /// <summary>What a record created from a master catalogue is given.</summary>
        public const string SetupMasterDefaultsView = "Setup.MasterDefaults.View";
        public const string SetupMasterDefaultsEdit = "Setup.MasterDefaults.Edit";
        public const string SetupVehiclesView = "Setup.Vehicles.View";
        public const string SetupVehiclesEdit = "Setup.Vehicles.Edit";
        public const string SetupSystemView = "Setup.System.View";
        public const string SetupUsersEdit = "Setup.Users.Edit";
        public const string SetupRolesEdit = "Setup.Roles.Edit";

        public const string DataAllBranches = "Data.AllBranches";

        /// <summary>
        /// The View / Edit / Post / Delete codes of a sales, purchase or service document,
        /// picked by document type - the document cards serve all four types from one action.
        /// </summary>
        public static string Document(string module, string? documentType, string action)
        {
            var document = documentType switch
            {
                "Quote" => "Quote",
                "Order" => "Order",
                "Invoice" => "Invoice",
                "Credit Memo" => "CreditMemo",
                _ => "Order"
            };

            return $"{module}.{document}.{action}";
        }
    }
}
