USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    022_AddItemPricing.sql

    Prices stop being typed in by hand. Two calculations are introduced, and this script
    gives them the columns and code tables they read.

      (A) The item card's own prices - Unit Price, Unit Cost, List Price - are worked out
          from the manufacturer's price list through Item_File_Price_Calc: a band of rules
          per make, per group of parts, each saying which catalogue category to start from
          and what percentage to add or take off.

      (B) The price on a document line is worked out from the item card through
          Item_Sales_Price_Calc, by the customer's price group, the order type and the
          group of parts.

    Item_Group, Item_File_Price_Calc and Item_Sales_Price_Calc already exist. What is
    missing is what they refer to.

    New tables
      Item_Sales_Price_Group : the customer's price band, so "VIP pays 10% less" is a row
                               and not a special case in code.
      Purch_Order_Type       : why the order was placed - stock replenishment, a rush order
                               - which a rule may price differently.

    New columns
      Item.Unit_Price, Item.List_Price : the two prices the card lacked. Unit_Cost existed.
      Item.Item_Group                  : which band of the make's parts this one belongs to.
      Item.Make_Code                   : the manufacturer, needed to find any rule at all.
      Customer.ItemSalesPriceGroup     : already present; it is reused, not duplicated.
      Purch_Order_Type on the sales and purchase headers, and on the posted ones, so a
      document keeps the type it was priced under.

    Empty string in a group column means "all of them". That is the table's own convention,
    kept here: it makes a rule that applies to everything one row rather than a null test
    in every comparison.

    Idempotent: tables and columns are created only when missing, seeds are MERGEd.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i 022_AddItemPricing.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ============================================================================
-- 1. Code tables
-- ============================================================================

IF OBJECT_ID('dbo.Item_Sales_Price_Group', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Item_Sales_Price_Group
    (
        Code        NVARCHAR(10)  NOT NULL,
        Description NVARCHAR(50)  NULL,
        CONSTRAINT PK_Item_Sales_Price_Group PRIMARY KEY CLUSTERED (Code)
    );
END
GO

IF OBJECT_ID('dbo.Purch_Order_Type', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Purch_Order_Type
    (
        Code        NVARCHAR(10)  NOT NULL,
        Description NVARCHAR(50)  NULL,
        CONSTRAINT PK_Purch_Order_Type PRIMARY KEY CLUSTERED (Code)
    );
END
GO

MERGE dbo.Item_Sales_Price_Group AS target
USING (VALUES
    ('ZAKL', N'Základní ceník'),
    ('VIP',  N'Zvýhodněný ceník')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Description = source.Description
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description) VALUES (source.Code, source.Description);
GO

MERGE dbo.Purch_Order_Type AS target
USING (VALUES
    ('STOCK',  N'Doplnění skladu'),
    ('URGENT', N'Urgentní objednávka')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Description = source.Description
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description) VALUES (source.Code, source.Description);
GO

-- ============================================================================
-- 2. The item card gains the prices and the classification a rule needs
-- ============================================================================

IF COL_LENGTH('dbo.Item', 'Unit_Price') IS NULL
    ALTER TABLE dbo.Item ADD Unit_Price DECIMAL(18,2) NULL;
GO

IF COL_LENGTH('dbo.Item', 'List_Price') IS NULL
    ALTER TABLE dbo.Item ADD List_Price DECIMAL(18,2) NULL;
GO

IF COL_LENGTH('dbo.Item', 'Item_Group') IS NULL
    ALTER TABLE dbo.Item ADD Item_Group NVARCHAR(10) NULL;
GO

IF COL_LENGTH('dbo.Item', 'Make_Code') IS NULL
    ALTER TABLE dbo.Item ADD Make_Code NVARCHAR(20) NULL;
GO

-- ============================================================================
-- 3. The order type travels on the document, and on what posting leaves behind
-- ============================================================================

IF COL_LENGTH('dbo.Sales_Invoice_Header', 'Purch_Order_Type') IS NULL
    ALTER TABLE dbo.Sales_Invoice_Header ADD Purch_Order_Type NVARCHAR(10) NULL;
GO

IF COL_LENGTH('dbo.Purchase_Header', 'Purch_Order_Type') IS NULL
    ALTER TABLE dbo.Purchase_Header ADD Purch_Order_Type NVARCHAR(10) NULL;
GO

IF COL_LENGTH('dbo.Posted_Sales_Invoice_Header', 'Purch_Order_Type') IS NULL
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Purch_Order_Type NVARCHAR(10) NULL;
GO

IF COL_LENGTH('dbo.Posted_Purchase_Invoice_Header', 'Purch_Order_Type') IS NULL
    ALTER TABLE dbo.Posted_Purchase_Invoice_Header ADD Purch_Order_Type NVARCHAR(10) NULL;
GO

-- ============================================================================
-- 4. Indexes the two calculations read by
-- ============================================================================

-- (A) picks a file rule by make and target, then sorts the few that match.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_File_Price_Calc_Lookup'
                 AND object_id = OBJECT_ID('dbo.Item_File_Price_Calc'))
    CREATE NONCLUSTERED INDEX IX_Item_File_Price_Calc_Lookup
        ON dbo.Item_File_Price_Calc (Make_Code, Item_Price_Base, Item_Group, Valid_From_Date);
GO

-- (B) picks a sales rule by make and target field.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Sales_Price_Calc_Lookup'
                 AND object_id = OBJECT_ID('dbo.Item_Sales_Price_Calc'))
    CREATE NONCLUSTERED INDEX IX_Item_Sales_Price_Calc_Lookup
        ON dbo.Item_Sales_Price_Calc (Make_Code, Price_Selection, Valid_From_Date);
GO

-- The item list is filtered by make and group on the new card.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Make_Group'
                 AND object_id = OBJECT_ID('dbo.Item'))
    CREATE NONCLUSTERED INDEX IX_Item_Make_Group ON dbo.Item (Make_Code, Item_Group);
GO

-- ============================================================================
-- 5. Rights
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    ('Master.Item.View',        N'Kartotéky', N'Karta zboží - zobrazení',            532),
    ('Master.Item.Edit',        N'Kartotéky', N'Karta zboží - úpravy',               533),
    ('Pricing.Recalc.Item',     N'Kartotéky', N'Přepočet cen jednoho zboží',         534),
    ('Pricing.Recalc.Make',     N'Kartotéky', N'Hromadný přepočet cen značky',       535),
    ('Setup.Pricing.View',      N'Nastavení', N'Cenotvorba - zobrazení nastavení',   650),
    ('Setup.Pricing.Edit',      N'Nastavení', N'Cenotvorba - úpravy nastavení',      651)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description, Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
GO

-- ADMIN gets every right, the rule 016 set up.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE p.Code IN ('Master.Item.View', 'Master.Item.Edit', 'Pricing.Recalc.Item',
                 'Pricing.Recalc.Make', 'Setup.Pricing.View', 'Setup.Pricing.Edit')
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);
GO

-- MANAGER sees and prices everything outside Setup; pricing is a commercial decision.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'MANAGER', p.Code
FROM dbo.Permission p
WHERE p.Code IN ('Master.Item.View', 'Master.Item.Edit', 'Pricing.Recalc.Item', 'Pricing.Recalc.Make')
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = 'MANAGER' AND r.Permission_Code = p.Code);
GO

-- Parts sales and the warehouse read the card. Recalculating is not theirs.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT source.Role_Code, source.Permission_Code
FROM (VALUES
    ('PARTS_SALES', 'Master.Item.View'),
    ('WAREHOUSE',   'Master.Item.View')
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
    ('ITEM', N'Kartotéky', N'Zboží', 'Items', 'Index', NULL,
     'bi-box-seam', 535, CAST(0 AS BIT), 'Master.Item.View')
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
GO

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('ITEM_GROUP',             N'Cenotvorba', N'Skupiny dílů',
     N'Pásma dílů v rámci značky (A-K), podle kterých se liší cenová pravidla.',
     'ItemGroups', 'Index', 710, 'Setup.Pricing.View'),
    ('ITEM_FILE_PRICE_CALC',   N'Cenotvorba', N'Výpočet cen z ceníku',
     N'Pravidla, jak z ceníku výrobce vzniknou ceny na kartě zboží.',
     'ItemFilePriceCalc', 'Index', 720, 'Setup.Pricing.View'),
    ('ITEM_SALES_PRICE_CALC',  N'Cenotvorba', N'Výpočet prodejních cen',
     N'Pravidla, jak z karty zboží vznikne cena na řádku dokladu.',
     'ItemSalesPriceCalc', 'Index', 730, 'Setup.Pricing.View'),
    ('ITEM_SALES_PRICE_GROUP', N'Cenotvorba', N'Skupiny zákazníků pro ceny',
     N'Cenová pásma zákazníků - kdo má jaké ceny.',
     'ItemSalesPriceGroups', 'Index', 740, 'Setup.Pricing.View'),
    ('PURCH_ORDER_TYPE',       N'Cenotvorba', N'Typy objednávek',
     N'Proč objednávka vznikla - doplnění skladu, urgentní dodávka.',
     'PurchOrderTypes', 'Index', 750, 'Setup.Pricing.View')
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

PRINT '022_AddItemPricing.sql hotovo.';
GO
