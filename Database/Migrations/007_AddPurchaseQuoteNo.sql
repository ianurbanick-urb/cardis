/*
    007_AddPurchaseQuoteNo.sql

    Adds Purchase_Header.Quote_No - set on an Order created by converting a Quote
    (PurchaseHeadersController.ConvertToOrder), mirroring Order_No on Invoices created
    by converting an Order.

    Safe to re-run: every step is guarded.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'Quote_No')
BEGIN
    ALTER TABLE dbo.Purchase_Header ADD Quote_No NVARCHAR(20) NULL;
END;

COMMIT TRANSACTION;
