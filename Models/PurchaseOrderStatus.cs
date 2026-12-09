namespace CARDIS.Models
{
    /// <summary>
    /// The states a purchase order moves through. "Draft" is what <c>New</c> has always
    /// written and stands for an open order, so it keeps that meaning here; receiving goods
    /// adds the two states between open and invoiced, and "Converted" stays what it was - the
    /// order was copied into an invoice wholesale (the pre-receipt shortcut).
    /// </summary>
    public static class PurchaseOrderStatus
    {
        public const string Open = "Draft";
        public const string PartiallyReceived = "Partially Received";
        public const string Received = "Received";
        public const string Converted = "Converted";

        /// <summary>
        /// A document in one of these states must not be edited any further - its quantities
        /// are already referenced by a receipt archive or an invoice.
        /// </summary>
        public static bool IsLocked(string? status) => status == Converted;
    }
}
