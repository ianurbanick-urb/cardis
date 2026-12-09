namespace CARDIS.Models
{
    /// <summary>
    /// The states a sales order moves through, shaped exactly like
    /// <see cref="PurchaseOrderStatus"/>. "Draft" is what <c>New</c> has always written and
    /// stands for an open order, so it keeps that meaning here; shipping goods adds the two
    /// states between open and invoiced, and "Converted" stays what it was - the order was
    /// copied into an invoice wholesale (the pre-shipment shortcut).
    /// </summary>
    public static class SalesOrderStatus
    {
        public const string Open = "Draft";
        public const string PartiallyShipped = "Partially Shipped";
        public const string Shipped = "Shipped";
        public const string Converted = "Converted";

        /// <summary>
        /// A document in one of these states must not be edited any further - its quantities
        /// are already referenced by a shipment archive or an invoice.
        /// </summary>
        public static bool IsLocked(string? status) => status == Converted;
    }
}
