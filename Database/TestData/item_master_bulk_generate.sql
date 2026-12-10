USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    item_master_bulk_generate.sql

    Fills the catalogue with volume, so the list page, its search and the lookup are
    exercised against something the size of a real manufacturer's catalogue rather than
    the handful of readable parts.

    Every generated row has a number starting 'GEN-', which is how
    item_master_bulk_cleanup.sql finds them again. Nothing else in the database is
    touched, and rows seeded by item_master_test_seed.sql are left alone.

    Count is set below; the default is 50 000.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i item_master_bulk_generate.sql
*/

DECLARE @Count INT = 50000;

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Started DATETIME2 = SYSDATETIME();

;WITH Numbers AS
(
    SELECT TOP (@Count)
           ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n
    FROM sys.all_objects a
    CROSS JOIN sys.all_objects b
),
Rows AS
(
    SELECT n,
           CASE WHEN n % 2 = 0 THEN 'BMW' ELSE 'MB' END AS Make_Code,
           'GEN-' + CASE WHEN n % 2 = 0 THEN 'B' ELSE 'M' END
                  + RIGHT('0000000' + CAST(n AS VARCHAR(7)), 7) AS No_,
           CHOOSE((n / 2) % 8 + 1,
                  N'Olejový filtr', N'Vzduchový filtr', N'Brzdové destičky', N'Brzdový kotouč',
                  N'Tlumič pérování', N'Řemen rozvodový', N'Svíčka zapalovací', N'Těsnění víka')
               AS Part_Name,
           CHOOSE((n / 2) % 8 + 1,
                  'FILTR OLEJ', 'FILTR VZDUCH', 'DESTICKY BRZDA', 'KOTOUC BRZDA',
                  'TLUMIC', 'REMEN ROZVOD', 'SVICKA', 'TESNENI')
               AS Search_Name,
           CHOOSE((n / 2) % 4 + 1, 'KS', 'SADA', 'BAL', 'KS') AS Unit,
           CHOOSE((n / 2) % 4 + 1, '0100', '0200', '0300', '0900') AS Item_Group
    FROM Numbers
)
INSERT INTO dbo.Item_Master
    (Make_Code, No_, Description, Description_2, Search_Description,
     Base_Unit_of_Measure, Item_Group, Product_Group, VAT_Group,
     Replaced_No, Alternative_No, Minimum_Quantity, Weight, Gross_Weight,
     Vehicle_Type, Vendor_No, Blocked, Last_Date_Modified)
SELECT r.Make_Code,
       r.No_,
       r.Part_Name,
       N'generovaný testovací díl ' + CAST(r.n AS NVARCHAR(10)),
       r.Search_Name + ' ' + CAST(r.n AS NVARCHAR(10)),
       r.Unit,
       r.Item_Group,
       CASE WHEN r.Make_Code = 'BMW' THEN 'BMW' ELSE NULL END,
       '21',
       NULL,
       NULL,
       1.00,
       CAST((r.n % 500) / 10.0 AS DECIMAL(18,2)),
       CAST((r.n % 500) / 10.0 + 0.5 AS DECIMAL(18,2)),
       CASE WHEN r.Make_Code = 'BMW' THEN N'3 (F30), 5 (G30)' ELSE N'C (W206), E (W214)' END,
       CASE WHEN r.Make_Code = 'BMW' THEN 'V0002' ELSE 'V0003' END,
       0,
       CAST(GETDATE() AS DATE)
FROM Rows r
WHERE NOT EXISTS (SELECT 1 FROM dbo.Item_Master m
                  WHERE m.Make_Code = r.Make_Code AND m.No_ = r.No_);

DECLARE @Inserted INT = @@ROWCOUNT;

-- One current price per generated part, so the catalogue is not priceless at volume.
INSERT INTO dbo.Item_Master_Price
    (Make_Code, Item_No, Item_Price_Category, Valid_From_Date, Valid_To_Date,
     Price, Qty_per_Price_Indication)
SELECT m.Make_Code, m.No_, 'LIST', '2026-01-01', NULL,
       CAST(100 + (CHECKSUM(m.No_) % 5000 + 5000) % 5000 AS DECIMAL(18,2)), 1.00
FROM dbo.Item_Master m
WHERE m.No_ LIKE 'GEN-%'
  AND NOT EXISTS (SELECT 1 FROM dbo.Item_Master_Price p
                  WHERE p.Make_Code = m.Make_Code
                    AND p.Item_No = m.No_
                    AND p.Item_Price_Category = 'LIST'
                    AND p.Valid_From_Date = '2026-01-01');

PRINT 'Vlozeno dilu: ' + CAST(@Inserted AS VARCHAR(10));
PRINT 'Cas (ms): ' + CAST(DATEDIFF(MILLISECOND, @Started, SYSDATETIME()) AS VARCHAR(10));
GO

SELECT COUNT(*) AS Generovano FROM dbo.Item_Master WHERE No_ LIKE 'GEN-%';
SELECT COUNT(*) AS Celkem     FROM dbo.Item_Master;
GO
