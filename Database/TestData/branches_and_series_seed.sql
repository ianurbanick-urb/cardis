USE [CARDIS_test];
GO

/*
    branches_and_series_seed.sql

    What the test database needs to show that branches and locations are real:

      - a second branch (BRNO) with its own location SKLAD-BRNO, so a user with
        Data.AllBranches has a second branch to see and an ordinary user has a branch to be
        kept out of,
      - number series per location, so a document number says where it was made:
        SKLAD1 keeps the series it has, SKLAD2 and SKLAD-BRNO get their own.

    Idempotent: every insert checks first, and the series rows are updated in place.
*/

-- A second branch, with its own warehouse.
INSERT INTO dbo.Branch (BranchID, TenantID, Code, Description)
SELECT NEWID(), (SELECT TOP 1 TenantID FROM dbo.Branch), N'BRNO', N'Brno'
WHERE NOT EXISTS (SELECT 1 FROM dbo.Branch WHERE Code = N'BRNO');

INSERT INTO dbo.Location (BranchID, Code, Description)
SELECT b.BranchID, N'SKLAD-BRNO', N'Sklad Brno'
FROM dbo.Branch b
WHERE b.Code = N'BRNO'
  AND NOT EXISTS (SELECT 1 FROM dbo.Location WHERE Code = N'SKLAD-BRNO');
GO

-- One series per location and document kind, so the number shows the location it came from.
MERGE dbo.Number_Series AS target
USING (VALUES
    ('SALES_ORDER_SKLAD2',  N'Prodejní objednávky - Sklad 2'),
    ('SALES_INVOICE_SKLAD2', N'Prodejní faktury - Sklad 2'),
    ('PURCH_ORDER_SKLAD2',  N'Nákupní objednávky - Sklad 2'),
    ('PURCH_RECEIPT_SKLAD2', N'Příjmy - Sklad 2'),
    ('SALES_ORDER_BRNO',    N'Prodejní objednávky - Brno'),
    ('SALES_INVOICE_BRNO',  N'Prodejní faktury - Brno')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Description = source.Description
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description, DefaultNos, ManualNos)
    VALUES (source.Code, source.Description, 1, 0);
GO

MERGE dbo.NumberSeriesLine AS target
USING (VALUES
    ('SALES_ORDER_SKLAD2',   'SO-SKLAD2-000'),
    ('SALES_INVOICE_SKLAD2', 'SI-SKLAD2-000'),
    ('PURCH_ORDER_SKLAD2',   'PO-SKLAD2-000'),
    ('PURCH_RECEIPT_SKLAD2', 'PR-SKLAD2-000'),
    ('SALES_ORDER_BRNO',     'SO-BRNO-000'),
    ('SALES_INVOICE_BRNO',   'SI-BRNO-000')
) AS source (SeriesCode, StartingNo)
ON target.SeriesCode = source.SeriesCode
WHEN NOT MATCHED BY TARGET THEN
    INSERT (SeriesCode, StartingDate, StartingNo, IncrementByNo)
    VALUES (source.SeriesCode, CAST(GETDATE() AS DATE), source.StartingNo, 1);
GO

-- Which series each location uses. SKLAD1 already has its rows from migration 017.
MERGE dbo.No_Series_Setup AS target
USING (VALUES
    (N'PRAHA', N'SKLAD2',     'SALES_ORDER',   'SALES_ORDER_SKLAD2'),
    (N'PRAHA', N'SKLAD2',     'SALES_INVOICE', 'SALES_INVOICE_SKLAD2'),
    (N'PRAHA', N'SKLAD2',     'PURCH_ORDER',   'PURCH_ORDER_SKLAD2'),
    (N'PRAHA', N'SKLAD2',     'PURCH_RECEIPT', 'PURCH_RECEIPT_SKLAD2'),
    (N'BRNO',  N'SKLAD-BRNO', 'SALES_ORDER',   'SALES_ORDER_BRNO'),
    (N'BRNO',  N'SKLAD-BRNO', 'SALES_INVOICE', 'SALES_INVOICE_BRNO')
) AS source (Branch_ID, Location_Code, Register_Code, No_Series_Code)
ON target.Branch_ID = source.Branch_ID
   AND target.Location_Code = source.Location_Code
   AND target.Register_Code = source.Register_Code
WHEN MATCHED THEN
    UPDATE SET No_Series_Code = source.No_Series_Code
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Branch_ID, Location_Code, Register_Code, No_Series_Code)
    VALUES (source.Branch_ID, source.Location_Code, source.Register_Code, source.No_Series_Code);
GO

SELECT b.Code AS Branch, l.Code AS Location,
       (SELECT COUNT(*) FROM dbo.No_Series_Setup s
        WHERE s.Branch_ID = b.Code AND s.Location_Code = l.Code) AS Series_Rows
FROM dbo.Location l
JOIN dbo.Branch b ON b.BranchID = l.BranchID
ORDER BY b.Code, l.Code;
GO
