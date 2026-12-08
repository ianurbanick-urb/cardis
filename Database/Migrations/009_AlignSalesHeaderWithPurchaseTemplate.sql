/*
    009_AlignSalesHeaderWithPurchaseTemplate.sql

    Brings Sales_Invoice_Header up to the same field set as Purchase_Header, so a Sales
    Quote/Order/Invoice/Credit Memo card can be laid out from the same template as the
    Purchase Order card (General / partner / Posting sections):
      - Sell_to_Customer_Name  (mirrors Purchase_Header.Buy_from_Vendor_Name)
      - Document_Date, Due_Date
      - Location_Code, Payment_Terms_Code, Payment_Method_Code

    Posted_Sales_Invoice_Header gets Document_Date/Due_Date as well, so the two dates
    survive posting the same way they already do on Posted_Purchase_Invoice_Header.

    All columns are nullable - existing rows keep NULL, nothing is backfilled, so no
    GO-separated batches are needed here (no statement references a column added in the
    same batch; see 005's header comment for when that matters).

    Safe to re-run: every ALTER is guarded by a sys.columns check.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- Sales_Invoice_Header: the fields the Purchase_Header template has
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Sell_to_Customer_Name')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Sell_to_Customer_Name NVARCHAR(100) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Document_Date')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Document_Date DATE NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Due_Date')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Due_Date DATE NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Location_Code')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Location_Code NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Payment_Terms_Code')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Payment_Terms_Code NVARCHAR(10) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Payment_Method_Code')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Payment_Method_Code NVARCHAR(10) NULL;
END;

-- ============================================================================
-- Posted_Sales_Invoice_Header: keep both dates after posting
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Document_Date')
BEGIN
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Document_Date DATE NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Due_Date')
BEGIN
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Due_Date DATE NULL;
END;

COMMIT TRANSACTION;
