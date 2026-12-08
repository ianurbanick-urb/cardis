/*
    005_AddSalesOrderDocumentType.sql

    Turns Sales_Invoice_Header/Sales_Invoice_Line from an Invoice-only table pair into a
    Document_Type-keyed family (Order/Invoice/...), mirroring Purchase_Header/Purchase_Line.
    Adds:
      - Sales_Invoice_Header.Document_Type (backfilled to 'Invoice' for existing rows),
        Sales_Invoice_Header.Order_No (set when an Invoice was created by converting an Order).
      - Sales_Invoice_Line.Document_Type (backfilled to 'Invoice').
      - Composite PK (Document_Type, Document_No) on the header, (Document_Type, Document_No,
        Line_No) on the line, replacing the old single/double-column PKs.
      - FK_SalesInvoiceLine_Header recreated as a composite FK on (Document_Type, Document_No).

    Safe to re-run: every step is guarded. PK constraint names are discovered at runtime
    (sys.key_constraints) rather than hardcoded, since SQL Server auto-generates them.

    GO-separated into batches: a batch that both adds a column and references it by name
    (UPDATE/ALTER COLUMN/ADD CONSTRAINT) fails to compile, because column existence is
    checked against the catalog as it was before the batch ran, not after the preceding
    statement in the same batch. The transaction still spans every batch below (sqlcmd
    keeps one connection/session for the whole script).

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Document_Type')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Document_Type NVARCHAR(50) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Order_No')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Order_No NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Document_Type')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line ADD Document_Type NVARCHAR(50) NULL;
END;
GO

UPDATE dbo.Sales_Invoice_Header SET Document_Type = 'Invoice' WHERE Document_Type IS NULL;
UPDATE dbo.Sales_Invoice_Line SET Document_Type = 'Invoice' WHERE Document_Type IS NULL;
GO

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Document_Type' AND is_nullable = 1)
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ALTER COLUMN Document_Type NVARCHAR(50) NOT NULL;
END;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Document_Type' AND is_nullable = 1)
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line ALTER COLUMN Document_Type NVARCHAR(50) NOT NULL;
END;
GO

-- ============================================================================
-- Drop the FK that depends on the header's old PK before reshaping either PK
-- ============================================================================

IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalesInvoiceLine_Header')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line DROP CONSTRAINT FK_SalesInvoiceLine_Header;
END;
GO

-- ============================================================================
-- Reshape Sales_Invoice_Header's PK to (Document_Type, Document_No)
-- ============================================================================

DECLARE @headerPkName NVARCHAR(128);
DECLARE @headerPkColCount INT;

SELECT @headerPkName = i.name
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND i.is_primary_key = 1;

SELECT @headerPkColCount = COUNT(*)
FROM sys.indexes i
JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND i.is_primary_key = 1;

IF @headerPkName IS NOT NULL AND @headerPkColCount = 1
BEGIN
    EXEC('ALTER TABLE dbo.Sales_Invoice_Header DROP CONSTRAINT [' + @headerPkName + ']');
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND is_primary_key = 1)
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header
        ADD CONSTRAINT PK_Sales_Invoice_Header PRIMARY KEY (Document_Type, Document_No);
END;
GO

-- ============================================================================
-- Reshape Sales_Invoice_Line's PK to (Document_Type, Document_No, Line_No)
-- ============================================================================

DECLARE @linePkName NVARCHAR(128);
DECLARE @linePkColCount INT;

SELECT @linePkName = i.name
FROM sys.indexes i
WHERE i.object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND i.is_primary_key = 1;

SELECT @linePkColCount = COUNT(*)
FROM sys.indexes i
JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
WHERE i.object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND i.is_primary_key = 1;

IF @linePkName IS NOT NULL AND @linePkColCount = 2
BEGIN
    EXEC('ALTER TABLE dbo.Sales_Invoice_Line DROP CONSTRAINT [' + @linePkName + ']');
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND is_primary_key = 1)
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line
        ADD CONSTRAINT PK_Sales_Invoice_Line PRIMARY KEY (Document_Type, Document_No, Line_No);
END;
GO

-- ============================================================================
-- Recreate the line -> header FK as a composite FK
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalesInvoiceLine_Header')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line
        ADD CONSTRAINT FK_SalesInvoiceLine_Header
        FOREIGN KEY (Document_Type, Document_No) REFERENCES dbo.Sales_Invoice_Header (Document_Type, Document_No);
END;
GO

COMMIT TRANSACTION;
