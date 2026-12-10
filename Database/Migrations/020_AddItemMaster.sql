USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    020_AddItemMaster.sql

    The manufacturer's parts catalogue and its price list - the source stock items are
    created from, not stock itself. A catalogue row says what a part is called, what it
    replaces and what it weighs; nothing about quantity, cost or location. Those stay in
    Item and Item_Ledger_Entry, which this migration does not touch.

    New tables
      - Item_Master       : one part of one make. The key is Make_Code + No_, because two
                            makes number their parts independently and the same number
                            means a different part under each.
      - Item_Master_Price : the price list. A row is a price of one category valid from a
                            date, so a price change is a new row and the old one keeps its
                            history instead of being overwritten.
      - Item_Price_Category : LIST, DEALER - whose price a row carries.
      - Unit_of_Measure   : KS, SADA, BAL, L, KG, M.

    No foreign keys, following the project's convention; the code checks what it writes.

    Indexes beyond the primary keys: the catalogue is expected to hold hundreds of
    thousands of rows and is read by part number across makes (a customer quotes a number,
    not a make) and by search description.

    Rights
      - Master.ItemMaster.View / .Edit for the catalogue pages.
      - The two new settings pages go under the existing Setup.Inventory.* rights, which
        016 already seeded - CARDIS names permission areas in English.

    Run it with sqlcmd -f 65001: it contains Czech captions and is saved as UTF-8.
    Only CREATE / ALTER and guarded inserts - nothing is dropped, and it can be run again.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- 1. The catalogue
-- ============================================================================

IF OBJECT_ID(N'dbo.Item_Master', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Item_Master
    (
        Make_Code            NVARCHAR(20) NOT NULL,
        No_                  NVARCHAR(20) NOT NULL,
        Description          NVARCHAR(50) NULL,
        Description_2        NVARCHAR(50) NULL,
        Search_Description   NVARCHAR(50) NULL,
        Base_Unit_of_Measure NVARCHAR(10) NULL,
        Item_Group           NVARCHAR(10) NULL,
        Product_Group        NVARCHAR(20) NULL,
        VAT_Group            NVARCHAR(20) NULL,
        Replaced_No          NVARCHAR(20) NULL,
        Alternative_No       NVARCHAR(20) NULL,
        Minimum_Quantity     DECIMAL(18,2) NULL,
        Weight               DECIMAL(18,2) NULL,
        Gross_Weight         DECIMAL(18,2) NULL,
        Vehicle_Type         NVARCHAR(80) NULL,
        Vendor_No            NVARCHAR(20) NULL,
        Blocked              BIT NOT NULL CONSTRAINT DF_ItemMaster_Blocked DEFAULT (0),
        Last_Date_Modified   DATE NULL,
        CONSTRAINT PK_Item_Master PRIMARY KEY (Make_Code, No_)
    );
END;

IF OBJECT_ID(N'dbo.Item_Master_Price', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Item_Master_Price
    (
        Make_Code                NVARCHAR(20) NOT NULL,
        Item_No                  NVARCHAR(20) NOT NULL,
        Item_Price_Category      NVARCHAR(10) NOT NULL,
        Valid_From_Date          DATE NOT NULL,
        Valid_To_Date            DATE NULL,
        Price                    DECIMAL(18,2) NOT NULL,
        Qty_per_Price_Indication DECIMAL(18,2) NOT NULL
            CONSTRAINT DF_ItemMasterPrice_Qty DEFAULT (1),
        CONSTRAINT PK_Item_Master_Price PRIMARY KEY
            (Make_Code, Item_No, Item_Price_Category, Valid_From_Date)
    );
END;

-- ============================================================================
-- 2. The two code tables behind it
-- ============================================================================

IF OBJECT_ID(N'dbo.Item_Price_Category', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Item_Price_Category
    (
        Code        NVARCHAR(10) NOT NULL CONSTRAINT PK_Item_Price_Category PRIMARY KEY,
        Description NVARCHAR(50) NULL
    );
END;

IF OBJECT_ID(N'dbo.Unit_of_Measure', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Unit_of_Measure
    (
        Code        NVARCHAR(10) NOT NULL CONSTRAINT PK_Unit_of_Measure PRIMARY KEY,
        Description NVARCHAR(50) NULL
    );
END;

COMMIT TRANSACTION;
GO

-- ============================================================================
-- 3. Indexes
--
--    IX_Item_Master_No answers "who makes part 11427566327" across every make, which is
--    how a counter clerk searches. The primary key cannot: it leads with Make_Code.
--    IX_Item_Master_Search is a covering index for the list page's substring search; a
--    LIKE '%x%' cannot seek, so this is there to keep the scan narrow.
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Master_No' AND object_id = OBJECT_ID(N'dbo.Item_Master'))
BEGIN
    CREATE INDEX IX_Item_Master_No ON dbo.Item_Master (No_)
        INCLUDE (Description, Search_Description, Product_Group, Blocked);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Master_Search' AND object_id = OBJECT_ID(N'dbo.Item_Master'))
BEGIN
    CREATE INDEX IX_Item_Master_Search ON dbo.Item_Master (Search_Description)
        INCLUDE (Description, Product_Group, Blocked);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Master_Price_Item' AND object_id = OBJECT_ID(N'dbo.Item_Master_Price'))
BEGIN
    -- The card reads one part's whole price list, newest validity first.
    CREATE INDEX IX_Item_Master_Price_Item
        ON dbo.Item_Master_Price (Make_Code, Item_No, Valid_From_Date DESC)
        INCLUDE (Item_Price_Category, Valid_To_Date, Price, Qty_per_Price_Indication);
END;
GO

-- ============================================================================
-- 4. Seeds of the code tables
-- ============================================================================

MERGE dbo.Unit_of_Measure AS target
USING (VALUES
    ('KS',   N'Kus'),
    ('SADA', N'Sada'),
    ('BAL',  N'Balení'),
    ('L',    N'Litr'),
    ('KG',   N'Kilogram'),
    ('M',    N'Metr')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description) VALUES (source.Code, source.Description);

MERGE dbo.Item_Price_Category AS target
USING (VALUES
    ('LIST',   N'Doporučená cena výrobce'),
    ('DEALER', N'Nákupní cena dealera')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description) VALUES (source.Code, source.Description);
GO

-- ============================================================================
-- 5. Rights
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    ('Master.ItemMaster.View', N'Kartotéky', N'Master zboží - zobrazení', 530),
    ('Master.ItemMaster.Edit', N'Kartotéky', N'Master zboží - úpravy',    531)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description, Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
GO

-- ADMIN gets every right, the same rule 016 set up.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE p.Code IN ('Master.ItemMaster.View', 'Master.ItemMaster.Edit')
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);

-- MANAGER sees everything outside Setup, also the same rule as 016.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'MANAGER', 'Master.ItemMaster.View'
WHERE NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = 'MANAGER' AND r.Permission_Code = 'Master.ItemMaster.View');

-- Parts sales and the warehouse read the catalogue; neither maintains it.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT source.Role_Code, source.Permission_Code
FROM (VALUES
    ('PARTS_SALES', 'Master.ItemMaster.View'),
    ('WAREHOUSE',   'Master.ItemMaster.View')
) AS source (Role_Code, Permission_Code)
WHERE EXISTS (SELECT 1 FROM dbo.[Role] r WHERE r.Code = source.Role_Code)
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = source.Role_Code
                    AND r.Permission_Code = source.Permission_Code);
GO

-- ============================================================================
-- 6. Menu and the Setup hub
-- ============================================================================

MERGE dbo.Menu_Item AS target
USING (VALUES
    ('ITEM_MASTER', N'Kartotéky', N'Master zboží', 'ItemMaster', 'Index', NULL,
     'bi-journal-text', 540, CAST(0 AS BIT), 'Master.ItemMaster.View')
) AS source (Code, Group_Name, Title, Controller, Action, Route_Values, Icon, Sort_Order, Hidden, Required_Permission)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Group_Name = source.Group_Name,
               Title = source.Title,
               Controller = source.Controller,
               Action = source.Action,
               Route_Values = source.Route_Values,
               Icon = source.Icon,
               Sort_Order = source.Sort_Order,
               Required_Permission = source.Required_Permission
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Group_Name, Title, Controller, Action, Route_Values, Icon, Sort_Order, Hidden, Required_Permission)
    VALUES (source.Code, source.Group_Name, source.Title, source.Controller, source.Action,
            source.Route_Values, source.Icon, source.Sort_Order, source.Hidden, source.Required_Permission);

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('ITEM_PRICE_CATEGORY', N'Sklad', N'Cenové kategorie',
     N'Kategorie cen katalogu výrobce - doporučená cena, cena dealera.',
     'ItemPriceCategories', 'Index', 630, 'Setup.Inventory.View'),
    ('UNIT_OF_MEASURE',     N'Sklad', N'Měrné jednotky',
     N'Jednotky, ve kterých se zboží eviduje a prodává.',
     'UnitsOfMeasure', 'Index', 640, 'Setup.Inventory.View')
) AS source (Code, Area, Title, Description, Controller, Action, Sort_Order, Required_Permission)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area,
               Title = source.Title,
               Description = source.Description,
               Controller = source.Controller,
               Action = source.Action,
               Sort_Order = source.Sort_Order,
               Required_Permission = source.Required_Permission
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Title, Description, Controller, Action, Sort_Order, Required_Permission)
    VALUES (source.Code, source.Area, source.Title, source.Description,
            source.Controller, source.Action, source.Sort_Order, source.Required_Permission);
GO

SELECT Code, Description FROM dbo.Unit_of_Measure ORDER BY Code;
SELECT Code, Description FROM dbo.Item_Price_Category ORDER BY Code;
SELECT Code, Area, Title FROM dbo.Setup_Item WHERE Area = N'Sklad' ORDER BY Sort_Order;
GO
