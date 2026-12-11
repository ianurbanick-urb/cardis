USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    item_from_master_test_seed.sql

    TEST DATA for creating stock items out of the catalogue. Two cases the real catalogue
    in this database cannot show on its own, because every number in it belongs to exactly
    one make:

      11421252464 under MB as well as BMW, so a typed number that the catalogue holds twice
                  has something to be ambiguous about.

      ITEM001 under MB, while the stock item ITEM001 is a BMW part. The Item table is keyed
              by number alone, so creating this one has to be refused - and that refusal is
              worth a test of its own.

    Both rows are given the fields an MB part normally carries in this catalogue, so they
    are indistinguishable from the rest apart from the number.

    Idempotent: MERGE on the catalogue's own key.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i item_from_master_test_seed.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

MERGE dbo.Item_Master AS target
USING (VALUES
    ('MB', '11421252464', N'Olejový filtr MB', N'OLEJOVY FILTR MB', 'KS', '0100', '21'),
    ('MB', 'ITEM001',     N'Kolizní díl MB',   N'KOLIZNI DIL MB',   'KS', '0100', '21')
) AS source (Make_Code, No_, Description, Search_Description, Base_Unit_of_Measure,
             Item_Group, VAT_Group)
ON target.Make_Code = source.Make_Code AND target.No_ = source.No_
WHEN MATCHED THEN
    UPDATE SET Description = source.Description,
               Search_Description = source.Search_Description,
               Base_Unit_of_Measure = source.Base_Unit_of_Measure,
               Item_Group = source.Item_Group,
               VAT_Group = source.VAT_Group,
               Blocked = 0
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Make_Code, No_, Description, Search_Description, Base_Unit_of_Measure,
            Item_Group, VAT_Group, Blocked)
    VALUES (source.Make_Code, source.No_, source.Description, source.Search_Description,
            source.Base_Unit_of_Measure, source.Item_Group, source.VAT_Group, 0);
GO

SELECT Make_Code, No_, Description, ISNULL(Product_Group, '(null)') AS Product_Group, Blocked
FROM dbo.Item_Master
WHERE No_ IN ('11421252464', 'ITEM001', '07119904553', '11317504451')
ORDER BY No_, Make_Code;
GO

/*
    Cleanup, if this test data is no longer wanted:

    DELETE FROM dbo.Item_Master WHERE Make_Code = 'MB' AND No_ IN ('11421252464', 'ITEM001');
*/

PRINT 'item_from_master_test_seed.sql hotovo.';
GO
