USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    item_master_bulk_cleanup.sql

    Removes what item_master_bulk_generate.sql made, and only that: rows whose part
    number starts 'GEN-'. The readable seed parts and everything else stay.

    Deleted in batches so the log does not grow to hold 50 000 rows at once.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i item_master_bulk_cleanup.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Started DATETIME2 = SYSDATETIME();
DECLARE @Prices INT = 0;
DECLARE @Parts INT = 0;
DECLARE @Batch INT = 1;

-- Prices first: a price row without its part would be unreachable from any page.
WHILE @Batch > 0
BEGIN
    DELETE TOP (5000) FROM dbo.Item_Master_Price WHERE Item_No LIKE 'GEN-%';

    SET @Batch = @@ROWCOUNT;
    SET @Prices = @Prices + @Batch;
END;

SET @Batch = 1;

WHILE @Batch > 0
BEGIN
    DELETE TOP (5000) FROM dbo.Item_Master WHERE No_ LIKE 'GEN-%';

    SET @Batch = @@ROWCOUNT;
    SET @Parts = @Parts + @Batch;
END;

PRINT 'Smazano cen: ' + CAST(@Prices AS VARCHAR(10));
PRINT 'Smazano dilu: ' + CAST(@Parts AS VARCHAR(10));
PRINT 'Cas (ms): ' + CAST(DATEDIFF(MILLISECOND, @Started, SYSDATETIME()) AS VARCHAR(10));
GO

SELECT COUNT(*) AS Zbyva_generovanych FROM dbo.Item_Master WHERE No_ LIKE 'GEN-%';
SELECT COUNT(*) AS Celkem             FROM dbo.Item_Master;
GO
