/*
    010_AlignSalesLineWithPurchaseTemplate.sql

    Finishes what 009 started on the header, now for the lines: Sales_Invoice_Line gets the
    two fields the Purchase_Line grid shows and the sales grid had to do without -
      - Unit_of_Measure      (resolved from the Item's Base Unit of Measure, like Purchase_Line)
      - Amount_Including_VAT (stored per line instead of being derived in the view)
    and Posted_Sales_Invoice_Line gets Amount_Including_VAT, which
    Posted_Purchase_Invoice_Line already has, so the figure survives posting.

    Existing rows are backfilled:
      - Amount_Including_VAT from Line_Amount and VAT_Percent (NULL stays NULL when there is
        no Line_Amount to compute from), for both the open and the posted lines.
      - Unit_of_Measure from Item.Base_Unit_of_Measure for lines of Type = 'Item'.

    GO-separated: see 005's header comment for why a batch that adds a column and then
    references it (UPDATE) in the same batch fails to compile. The transaction still spans
    every batch below (sqlcmd keeps one session for the whole script).

    Safe to re-run: every ALTER is guarded, and each UPDATE only touches rows that are still
    NULL.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Unit_of_Measure')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line ADD Unit_of_Measure NVARCHAR(10) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Amount_Including_VAT')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line ADD Amount_Including_VAT DECIMAL(18, 2) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Line') AND name = 'Amount_Including_VAT')
BEGIN
    ALTER TABLE dbo.Posted_Sales_Invoice_Line ADD Amount_Including_VAT DECIMAL(18, 2) NULL;
END;
GO

UPDATE dbo.Sales_Invoice_Line
SET Amount_Including_VAT = Line_Amount * (1 + ISNULL(VAT_Percent, 0) / 100.0)
WHERE Amount_Including_VAT IS NULL AND Line_Amount IS NOT NULL;

UPDATE dbo.Posted_Sales_Invoice_Line
SET Amount_Including_VAT = Line_Amount * (1 + ISNULL(VAT_Percent, 0) / 100.0)
WHERE Amount_Including_VAT IS NULL AND Line_Amount IS NOT NULL;

UPDATE l
SET l.Unit_of_Measure = i.Base_Unit_of_Measure
FROM dbo.Sales_Invoice_Line l
JOIN dbo.Item i ON i.Code = l.No_
WHERE l.Type = 'Item' AND l.Unit_of_Measure IS NULL AND i.Base_Unit_of_Measure IS NOT NULL;
GO

COMMIT TRANSACTION;
