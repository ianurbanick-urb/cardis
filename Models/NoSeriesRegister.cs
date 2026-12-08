namespace CARDIS.Models
{
    public record NoSeriesRegister(string Code, string Section, string Name);

    public static class NoSeriesRegisters
    {
        public const string Customer = "CUSTOMER";
        public const string Vendor = "VENDOR";
        public const string PurchaseOrder = "PURCH_ORDER";
        public const string PurchaseInvoice = "PURCH_INVOICE";
        public const string PurchaseQuote = "PURCH_QUOTE";
        public const string PurchaseCreditMemo = "PURCH_CREDIT_MEMO";
        public const string SalesInvoice = "SALES_INVOICE";
        public const string SalesOrder = "SALES_ORDER";
        public const string SalesQuote = "SALES_QUOTE";
        public const string SalesCreditMemo = "SALES_CREDIT_MEMO";

        public static readonly IReadOnlyList<NoSeriesRegister> All = new[]
        {
            new NoSeriesRegister(Vendor, "Purchase", "Vendor"),
            new NoSeriesRegister(PurchaseQuote, "Purchase", "Purchase Quote"),
            new NoSeriesRegister(PurchaseOrder, "Purchase", "Purchase Order"),
            new NoSeriesRegister(PurchaseInvoice, "Purchase", "Purchase Invoice"),
            new NoSeriesRegister(PurchaseCreditMemo, "Purchase", "Purchase Credit Memo"),
            new NoSeriesRegister(Customer, "Sales", "Customer"),
            new NoSeriesRegister(SalesQuote, "Sales", "Sales Quote"),
            new NoSeriesRegister(SalesOrder, "Sales", "Sales Order"),
            new NoSeriesRegister(SalesInvoice, "Sales", "Sales Invoice"),
            new NoSeriesRegister(SalesCreditMemo, "Sales", "Sales Credit Memo"),
        };
    }
}
