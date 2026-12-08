/*
    008_AddCreditMemoSupport.sql

    Adds Document_Type to Posted_Purchase_Invoice_Header and Posted_Sales_Invoice_Header
    (backfilled to 'Invoice' for existing rows) so a posted Credit Memo can be told apart
    from a posted Invoice. No PK/FK change - Document_No stays the single key on these
    tables, since Invoice and Credit Memo numbers come from distinct No. Series and don't
    collide in practice.

    GO-separated: see 005's header comment for why a batch that adds a column and then
    references it (UPDATE/ALTER COLUMN) in the same batch fails to compile.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Header') AND name = 'Document_Type')
BEGIN
    ALTER TABLE dbo.Posted_Purchase_Invoice_Header ADD Document_Type NVARCHAR(50) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Document_Type')
BEGIN
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Document_Type NVARCHAR(50) NULL;
END;
GO

UPDATE dbo.Posted_Purchase_Invoice_Header SET Document_Type = 'Invoice' WHERE Document_Type IS NULL;
UPDATE dbo.Posted_Sales_Invoice_Header SET Document_Type = 'Invoice' WHERE Document_Type IS NULL;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Header') AND name = 'Document_Type' AND is_nullable = 1)
BEGIN
    ALTER TABLE dbo.Posted_Purchase_Invoice_Header ALTER COLUMN Document_Type NVARCHAR(50) NOT NULL;
END;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Document_Type' AND is_nullable = 1)
BEGIN
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ALTER COLUMN Document_Type NVARCHAR(50) NOT NULL;
END;
GO

COMMIT TRANSACTION;
