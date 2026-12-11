USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    024_AddItemCreateFromMaster.sql

    A stock item stops being typed in. Quote a part number the dealer does not stock yet
    and it is created from the manufacturer's catalogue there and then, with the groups,
    the unit and the prices the earlier phases worked out.

    New column
      Item.Created_From_Master : tells a created item from one somebody wrote by hand.
                                 Worth knowing when a catalogue load turns out to be wrong
                                 and the items made from it have to be found again.

    New permission
      Item.CreateFromMaster    : creating an item is not the same as naming one on a line.
                                 It adds a row to the dealer's own stock list, so it is a
                                 right of its own - granted to whoever is at the counter or
                                 in the warehouse, since they are the ones who hit a part
                                 that is not stocked yet.

    Menu
      The Item Master page leaves the left menu. It is no longer somewhere to go on its own;
      it is where the stock list sends you when a part is not in stock. The row is hidden
      rather than deleted, so the page, its permission and any bookmark still work.

    Idempotent: the column is added only when missing, seeds are MERGEd, the menu row is
    hidden by a plain UPDATE.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i 024_AddItemCreateFromMaster.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ============================================================================
-- 1. The column
-- ============================================================================

IF COL_LENGTH('dbo.Item', 'Created_From_Master') IS NULL
BEGIN
    ALTER TABLE dbo.Item
    ADD Created_From_Master BIT NOT NULL
        CONSTRAINT DF_Item_Created_From_Master DEFAULT 0;
END
GO

-- ============================================================================
-- 2. The permission
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    ('Item.CreateFromMaster', N'Kartotéky', N'Zakládání zboží z katalogu výrobce', 536)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description, Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
GO

-- The counter and the warehouse are the ones who meet a part that is not stocked yet, and
-- the administrator holds every right. A manager prices parts but does not serve them, so
-- the right is not granted there.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT source.Role_Code, 'Item.CreateFromMaster'
FROM (VALUES ('ADMIN'), ('PARTS_SALES'), ('WAREHOUSE')) AS source (Role_Code)
WHERE EXISTS (SELECT 1 FROM dbo.[Role] r WHERE r.Code = source.Role_Code)
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = source.Role_Code
                    AND r.Permission_Code = 'Item.CreateFromMaster');
GO

-- ============================================================================
-- 3. The catalogue leaves the menu
-- ============================================================================

UPDATE dbo.Menu_Item
SET Hidden = 1
WHERE Code = 'ITEM_MASTER';
GO

SELECT Code, Title, Controller, Hidden FROM dbo.Menu_Item WHERE Code IN ('ITEM', 'ITEM_MASTER');

SELECT Role_Code, Permission_Code FROM dbo.Role_Permission
WHERE Permission_Code = 'Item.CreateFromMaster' ORDER BY Role_Code;
GO

PRINT '024_AddItemCreateFromMaster.sql hotovo.';
GO
