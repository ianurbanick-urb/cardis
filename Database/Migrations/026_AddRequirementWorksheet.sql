USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    026_AddRequirementWorksheet.sql

    Sešit požadavků: fronta řádků "co je potřeba objednat". Není to nákupní objednávka
    a nepatří do nákupních tabulek - je to pracovní seznam mezi tím, co někdo slíbil
    zákazníkovi, a tím, co se u dodavatele skutečně objedná.

    Nové tabulky
      Requirement_Worksheet      : samotný sešit. Jeden na lokaci stačí ("DILY-SKLAD1"),
                                   ale víc jich jde založit ručně.
      Requirement_Worksheet_Line : řádek fronty. Reserved_Quantity je součet otevřených
                                   rezervací typu Worksheet na tomhle řádku (počítá se ze
                                   záznamů, nikdy se nepřičítá), Extra_Quantity je co
                                   nákupčí přidal navíc, Quantity je součet obou.
                                   Řádky jsou pracovní data: řádek ze zrušené rezervace,
                                   po kterém nic nezbylo, se maže. Záznamy rezervací
                                   zůstávají v historii.

    Nový sloupec
      Item.Vendor_No : obvyklý dodavatel zboží. Master ho nese, karta zboží ho dosud
                       neměla, takže sešit neměl odkud vzít navrženého dodavatele.
                       Jednorázový doplněk níž ho u existujícího zboží načte z master.

    Číselník
      Purch_Order_Type : doplněno ZAKAZ (zákaznická). STOCK a URGENT už existují
                         s vlastními popisy, takže se nepřepisují.

    Nová oprávnění
      Purchase.Worksheet.View / .Edit

    Menu a Setup
      Položka "Sešit požadavků" ve skupině Nákup a dlaždice správy sešitů v Setupu.

    Idempotentní: tabulky a sloupce se zakládají jen když chybí, číselníky přes MERGE
    nebo INSERT ... WHERE NOT EXISTS. Nic se nemaže.

    Spouštět z tohoto adresáře:
        sqlcmd -S SQL2019 -E -f 65001 -i 026_AddRequirementWorksheet.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

-- ============================================================================
-- 1. Requirement_Worksheet
-- ============================================================================

IF OBJECT_ID(N'dbo.Requirement_Worksheet', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Requirement_Worksheet
    (
        Code               NVARCHAR(20) NOT NULL CONSTRAINT PK_Requirement_Worksheet PRIMARY KEY,
        [Description]      NVARCHAR(50) NULL,
        Location_Code      NVARCHAR(10) NULL,

        -- Typ objednávky, který dostane každý nový řádek tohoto sešitu.
        Default_Order_Type NVARCHAR(10) NULL
    );
END;
GO

-- ============================================================================
-- 2. Requirement_Worksheet_Line
-- ============================================================================

IF OBJECT_ID(N'dbo.Requirement_Worksheet_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Requirement_Worksheet_Line
    (
        Worksheet_Code    NVARCHAR(20) NOT NULL,
        Line_No           INT NOT NULL,

        Item_No           NVARCHAR(20) NULL,
        Make_Code         NVARCHAR(20) NULL,
        [Description]     NVARCHAR(100) NULL,
        Location_Code     NVARCHAR(10) NULL,
        Unit_of_Measure   NVARCHAR(10) NULL,

        -- Součet otevřených rezervací typu Worksheet na tomhle řádku. Cache, ne účetnictví:
        -- vždy se přepočítá ze záznamů, nikdy se nepřičítá.
        Reserved_Quantity DECIMAL(18,2) NOT NULL
            CONSTRAINT DF_ReqWorksheetLine_Reserved DEFAULT (0),

        -- Co nákupčí přidal nad slíbené - doplnění skladu při té příležitosti.
        Extra_Quantity    DECIMAL(18,2) NOT NULL
            CONSTRAINT DF_ReqWorksheetLine_Extra DEFAULT (0),

        -- Vždy Reserved_Quantity + Extra_Quantity. Uložené, aby se dalo filtrovat a sčítat.
        Quantity          DECIMAL(18,2) NOT NULL
            CONSTRAINT DF_ReqWorksheetLine_Quantity DEFAULT (0),

        Vendor_No         NVARCHAR(20) NULL,
        Purch_Order_Type  NVARCHAR(10) NULL,
        Needed_Date       DATE NULL,
        Unit_Cost         DECIMAL(18,2) NULL,

        -- Reservation = přišlo z prodejní objednávky, MinStock = z minimálních zásob
        -- (zatím nic nezapisuje), Manual = někdo to napsal sám.
        [Source]          NVARCHAR(15) NULL,

        Created_By        NVARCHAR(50) NULL,
        Created_Date      DATETIME2 NOT NULL
            CONSTRAINT DF_ReqWorksheetLine_Created DEFAULT (SYSDATETIME()),

        CONSTRAINT PK_Requirement_Worksheet_Line PRIMARY KEY (Worksheet_Code, Line_No)
    );
END;
GO

-- Rezervace hledá, jestli pro tohle zboží na téhle lokaci už řádek je, než založí nový.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Requirement_Worksheet_Line') AND name = 'IX_ReqWorksheetLine_Item')
BEGIN
    CREATE INDEX IX_ReqWorksheetLine_Item
        ON dbo.Requirement_Worksheet_Line (Worksheet_Code, Item_No, Location_Code);
END;

-- Souhrn podle dodavatele je to první, na co se nákupčí na stránce dívá.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Requirement_Worksheet_Line') AND name = 'IX_ReqWorksheetLine_Vendor')
BEGIN
    CREATE INDEX IX_ReqWorksheetLine_Vendor
        ON dbo.Requirement_Worksheet_Line (Worksheet_Code, Vendor_No);
END;
GO

-- ============================================================================
-- 3. Item.Vendor_No
-- ============================================================================

IF COL_LENGTH(N'dbo.Item', N'Vendor_No') IS NULL
BEGIN
    ALTER TABLE dbo.Item ADD Vendor_No NVARCHAR(20) NULL;
END;
GO

-- Doplnění z master: stejná značka a stejné číslo, jen kde na kartě nic není a master
-- dodavatele nese. Jednorázové v tom smyslu, že po doplnění nemá co dělat.
UPDATE i
SET Vendor_No = LTRIM(RTRIM(m.Vendor_No))
FROM dbo.Item i
JOIN dbo.Item_Master m
  ON m.No_ = i.Code
 AND ISNULL(m.Make_Code, N'') = ISNULL(i.Make_Code, N'')
WHERE ISNULL(i.Vendor_No, N'') = N''
  AND ISNULL(m.Vendor_No, N'') <> N''
  -- Dodavatel, kterého tenhle dealer nemá, není lepší než prázdno.
  AND EXISTS (SELECT 1 FROM dbo.Vendor v WHERE v.No_ = LTRIM(RTRIM(m.Vendor_No)));
GO

-- ============================================================================
-- 4. Typy objednávek
-- ============================================================================

-- Jen co chybí: STOCK a URGENT už mají popisy, které někdo napsal, a ty se nepřepisují.
INSERT INTO dbo.Purch_Order_Type (Code, [Description])
SELECT source.Code, source.[Description]
FROM (VALUES
    ('STOCK',  N'Skladová'),
    ('ZAKAZ',  N'Zákaznická'),
    ('URGENT', N'Naléhavá')
) AS source (Code, [Description])
WHERE NOT EXISTS (SELECT 1 FROM dbo.Purch_Order_Type t WHERE t.Code = source.Code);
GO

-- ============================================================================
-- 5. Výchozí sešit na každé existující lokaci
-- ============================================================================

INSERT INTO dbo.Requirement_Worksheet (Code, [Description], Location_Code, Default_Order_Type)
SELECT
    N'DILY-' + l.Code,
    LEFT(N'Díly ' + ISNULL(l.[Description], l.Code), 50),
    l.Code,
    'ZAKAZ'
FROM dbo.Location l
WHERE NOT EXISTS (SELECT 1 FROM dbo.Requirement_Worksheet w WHERE w.Code = N'DILY-' + l.Code);
GO

-- ============================================================================
-- 6. Oprávnění
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    ('Purchase.Worksheet.View', N'Nákup', N'Sešit požadavků - zobrazit',        155),
    ('Purchase.Worksheet.Edit', N'Nákup', N'Sešit požadavků - upravovat řádky', 156)
) AS source (Code, Area, [Description], Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, [Description] = source.[Description], Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, [Description], Sort_Order)
    VALUES (source.Code, source.Area, source.[Description], source.Sort_Order);
GO

-- ADMIN má vždy všechno - stejný blanket INSERT jako v 016, aby nová práva nevypadla.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);

-- MANAGER vidí všechno kromě nastavení - platí i pro nový .View.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'MANAGER', p.Code
FROM dbo.Permission p
WHERE (p.Code LIKE '%.View' OR p.Code = 'Data.AllBranches')
  AND p.Code NOT LIKE 'Setup.%'
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r WHERE r.Role_Code = 'MANAGER' AND r.Permission_Code = p.Code);

INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT source.Role_Code, source.Permission_Code
FROM (VALUES
    -- Prodejce dílů frontu plní (jeho rezervace do ní padají) a upravuje.
    ('PARTS_SALES', 'Purchase.Worksheet.View'),
    ('PARTS_SALES', 'Purchase.Worksheet.Edit'),
    -- Skladník ji vidí a upravuje: doplnění skladu "když už se objednává" je jeho.
    ('WAREHOUSE',   'Purchase.Worksheet.View'),
    ('WAREHOUSE',   'Purchase.Worksheet.Edit')
) AS source (Role_Code, Permission_Code)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Role_Permission existing
    WHERE existing.Role_Code = source.Role_Code
      AND existing.Permission_Code = source.Permission_Code);
GO

-- ============================================================================
-- 7. Položka v menu Nákup
-- ============================================================================

MERGE dbo.Menu_Item AS target
USING (VALUES
    ('PURCH_WORKSHEET', N'Nákup', N'Sešit požadavků', 'RequirementWorksheet', 'Index',
     NULL, 'bi-list-check', 315, CAST(0 AS BIT), 'Purchase.Worksheet.View')
) AS source (Code, Group_Name, Title, Controller, [Action], Route_Values, Icon, Sort_Order, Hidden, Required_Permission)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Group_Name = source.Group_Name,
               Title = source.Title,
               Controller = source.Controller,
               [Action] = source.[Action],
               Route_Values = source.Route_Values,
               Icon = source.Icon,
               Sort_Order = source.Sort_Order,
               Hidden = source.Hidden,
               Required_Permission = source.Required_Permission
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Group_Name, Title, Controller, [Action], Route_Values, Icon, Sort_Order, Hidden, Required_Permission)
    VALUES (source.Code, source.Group_Name, source.Title, source.Controller, source.[Action],
            source.Route_Values, source.Icon, source.Sort_Order, source.Hidden, source.Required_Permission);
GO

-- ADMIN vidí každou položku menu (blanket jako v 014).
INSERT INTO dbo.Role_Menu_Item (Role_Code, Menu_Item_Code)
SELECT 'ADMIN', m.Code
FROM dbo.Menu_Item m
WHERE NOT EXISTS (SELECT 1 FROM dbo.Role_Menu_Item r WHERE r.Role_Code = 'ADMIN' AND r.Menu_Item_Code = m.Code);

INSERT INTO dbo.Role_Menu_Item (Role_Code, Menu_Item_Code)
SELECT source.Role_Code, source.Menu_Item_Code
FROM (VALUES
    ('MANAGER',     'PURCH_WORKSHEET'),
    ('PARTS_SALES', 'PURCH_WORKSHEET'),
    ('WAREHOUSE',   'PURCH_WORKSHEET')
) AS source (Role_Code, Menu_Item_Code)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Role_Menu_Item existing
    WHERE existing.Role_Code = source.Role_Code
      AND existing.Menu_Item_Code = source.Menu_Item_Code);
GO

-- ============================================================================
-- 8. Dlaždice v Setupu
-- ============================================================================

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('REQ_WORKSHEET', N'Nákup', N'Sešity požadavků',
     N'Kód, popis, lokace a výchozí typ objednávky. Sešit lokace vzniká sám, tady se dá přejmenovat nebo přidat další.',
     'RequirementWorksheets', 'Index', 420, 'Purchase.Worksheet.Edit')
) AS source (Code, Area, Title, [Description], Controller, [Action], Sort_Order, Required_Permission)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area,
               Title = source.Title,
               [Description] = source.[Description],
               Controller = source.Controller,
               [Action] = source.[Action],
               Sort_Order = source.Sort_Order,
               Required_Permission = source.Required_Permission
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Title, [Description], Controller, [Action], Sort_Order, Required_Permission)
    VALUES (source.Code, source.Area, source.Title, source.[Description],
            source.Controller, source.[Action], source.Sort_Order, source.Required_Permission);
GO

COMMIT TRANSACTION;
GO

SELECT Code, [Description], Location_Code, Default_Order_Type FROM dbo.Requirement_Worksheet ORDER BY Code;
SELECT Code, [Description] FROM dbo.Purch_Order_Type ORDER BY Code;
SELECT COUNT(*) AS items_with_vendor FROM dbo.Item WHERE ISNULL(Vendor_No, N'') <> N'';
SELECT Role_Code, Permission_Code FROM dbo.Role_Permission
WHERE Permission_Code LIKE 'Purchase.Worksheet.%' ORDER BY Permission_Code, Role_Code;
SELECT Code, Group_Name, Title, Sort_Order FROM dbo.Menu_Item WHERE Code = 'PURCH_WORKSHEET';
SELECT Code, Area, Title FROM dbo.Setup_Item WHERE Code = 'REQ_WORKSHEET';
GO
