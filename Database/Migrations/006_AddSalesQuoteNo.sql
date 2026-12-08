/*
    006_AddSalesQuoteNo.sql

    Adds Sales_Invoice_Header.Quote_No - set on an Order created by converting a Quote
    (SalesInvoiceHeadersController.ConvertToOrder), mirroring Order_No on Invoices created
    by converting an Order.

    Safe to re-run: every step is guarded.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Quote_No')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Quote_No NVARCHAR(20) NULL;
END;

COMMIT TRANSACTION;
