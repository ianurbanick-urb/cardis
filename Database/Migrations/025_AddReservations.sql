USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    025_AddReservations.sql

    Rezervace zboží: závazek, že konkrétní kus zásoby (vrstva Item_Ledger_Entry) nebo
    konkrétní očekávaný kus (řádek nákupní objednávky) patří konkrétnímu řádku prodejní
    objednávky. Ne "na lokaci je 10 kusů volných", ale "tyto 3 kusy z vrstvy 412 jsou
    Novákovy".

    Nová tabulka
      Reservation_Entry        : jeden záznam = jeden závazek mezi poptávkou (řádek dokladu)
                                 a zdrojem (vrstva nebo nákupní řádek). Záznamy se nikdy
                                 nemažou - Status se přepne na Closed nebo Canceled a uloží
                                 se, kdo a kdy to udělal. Tím je vidět historie.

    Nové sloupce (součet otevřených rezervací, vždy přepočítaný, nikdy přičítaný)
      Item_Ledger_Entry.Reserved_Quantity : kolik z Remaining_Quantity vrstvy je slíbeno.
      Sales_Invoice_Line.Reserved_Quantity: kolik z řádku je kryto rezervací.
      Purchase_Line.Reserved_Quantity     : sloupec už existoval jako NULL (dědictví BC),
                                            teď je NOT NULL DEFAULT 0 jako ostatní dva.

    Nová oprávnění
      Sales.Order.Reserve           : rezervovat na řádku prodejní objednávky.
      Sales.Order.CancelReservation : zrušit rezervaci - jiné právo než ji založit, protože
                                      zrušení pouští zboží někomu jinému.
      Inventory.Reservation.View    : vidět přehled rezervací.

    Setup
      Nová dlaždice "Rezervace - přehled" v oblasti Sklad. Dočasná diagnostická stránka,
      než rezervace dostanou UI přímo na objednávce.

    Idempotentní: tabulka a sloupce se zakládají jen když chybí, číselníky jdou přes MERGE,
    přiřazení k rolím přes INSERT ... WHERE NOT EXISTS. Nic se nemaže.

    Spouštět z tohoto adresáře:
        sqlcmd -S SQL2019 -E -f 65001 -i 025_AddReservations.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

-- ============================================================================
-- 1. Reservation_Entry
-- ============================================================================

IF OBJECT_ID(N'dbo.Reservation_Entry', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Reservation_Entry
    (
        Entry_No            INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Reservation_Entry PRIMARY KEY,

        -- Open = platná rezervace, Closed = splněná nebo převedená, Canceled = zrušená uživatelem.
        [Status]            NVARCHAR(10) NOT NULL CONSTRAINT DF_ReservationEntry_Status DEFAULT (N'Open'),

        -- Stock = vrstva na skladě, PurchaseLine = řádek nákupní objednávky,
        -- Worksheet = řádek sešitu požadavků (přijde v dalším úkolu).
        Reservation_Type    NVARCHAR(20) NOT NULL,

        Item_No             NVARCHAR(20) NOT NULL,
        Location_Code       NVARCHAR(10) NOT NULL,

        -- Vždy kladné. Směr dává Source_Type (poptávka) proti zdroji.
        Quantity            DECIMAL(18,2) NOT NULL,

        -- Poptávka: zatím jen SalesLine, později ServiceLine.
        Source_Type         NVARCHAR(20) NOT NULL,
        Source_Document_No  NVARCHAR(20) NOT NULL,
        Source_Line_No      INT NOT NULL,

        -- Zdroj u typu Stock.
        Supply_Entry_No     INT NULL,

        -- Zdroj u typu PurchaseLine (později Worksheet).
        Supply_Document_No  NVARCHAR(20) NULL,
        Supply_Line_No      INT NULL,

        -- Záznam, ze kterého tento vznikl převodem nebo dělením.
        Parent_Entry_No     INT NULL,

        Created_By          NVARCHAR(256) NULL,
        Created_Date        DATETIME2 NOT NULL CONSTRAINT DF_ReservationEntry_Created DEFAULT (SYSDATETIME()),

        -- Kdo a kdy naposledy změnil stav. U nově založeného záznamu shodné s Created_*.
        Status_Changed_By   NVARCHAR(256) NULL,
        Status_Changed_Date DATETIME2 NOT NULL CONSTRAINT DF_ReservationEntry_StatusChanged DEFAULT (SYSDATETIME())
    );
END;

-- Po řádku dokladu se ptá každá akce na kartě i kontrola změny řádku.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Reservation_Entry') AND name = 'IX_Reservation_Entry_Source')
BEGIN
    CREATE INDEX IX_Reservation_Entry_Source
        ON dbo.Reservation_Entry (Source_Type, Source_Document_No, Source_Line_No, [Status]);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Reservation_Entry') AND name = 'IX_Reservation_Entry_SupplyEntry')
BEGIN
    CREATE INDEX IX_Reservation_Entry_SupplyEntry
        ON dbo.Reservation_Entry (Supply_Entry_No);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Reservation_Entry') AND name = 'IX_Reservation_Entry_SupplyDocument')
BEGIN
    CREATE INDEX IX_Reservation_Entry_SupplyDocument
        ON dbo.Reservation_Entry (Supply_Document_No, Supply_Line_No);
END;

-- Dostupnost položky na lokaci se počítá přes tenhle index.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Reservation_Entry') AND name = 'IX_Reservation_Entry_Item')
BEGIN
    CREATE INDEX IX_Reservation_Entry_Item
        ON dbo.Reservation_Entry (Item_No, Location_Code, [Status]);
END;

-- ============================================================================
-- 2. Reserved_Quantity - odvozený součet otevřených rezervací
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Item_Ledger_Entry') AND name = 'Reserved_Quantity')
BEGIN
    ALTER TABLE dbo.Item_Ledger_Entry
        ADD Reserved_Quantity DECIMAL(18,2) NOT NULL
            CONSTRAINT DF_ItemLedgerEntry_ReservedQuantity DEFAULT (0);
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Reserved_Quantity')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line
        ADD Reserved_Quantity DECIMAL(18,2) NOT NULL
            CONSTRAINT DF_SalesInvoiceLine_ReservedQuantity DEFAULT (0);
END;

COMMIT TRANSACTION;
GO

-- Purchase_Line.Reserved_Quantity existuje z prvotního návrhu jako NULL a nikdy se
-- nepoužil. Srovnán s ostatními dvěma: prázdné hodnoty na nulu, pak NOT NULL a default.
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Line') AND name = 'Reserved_Quantity' AND is_nullable = 1)
BEGIN
    UPDATE dbo.Purchase_Line SET Reserved_Quantity = 0 WHERE Reserved_Quantity IS NULL;

    ALTER TABLE dbo.Purchase_Line ALTER COLUMN Reserved_Quantity DECIMAL(18,2) NOT NULL;
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.Purchase_Line') AND name = 'DF_PurchaseLine_ReservedQuantity')
BEGIN
    ALTER TABLE dbo.Purchase_Line
        ADD CONSTRAINT DF_PurchaseLine_ReservedQuantity DEFAULT (0) FOR Reserved_Quantity;
END;
GO

-- ============================================================================
-- 3. Oprávnění
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    ('Sales.Order.Reserve',           N'Prodej', N'Prodejní objednávky - rezervovat zboží',       124),
    ('Sales.Order.CancelReservation', N'Prodej', N'Prodejní objednávky - zrušit rezervaci',       125),
    ('Inventory.Reservation.View',    N'Sklad',  N'Rezervace - přehled a dostupnost',             620)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description, Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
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
    -- Prodejce dílů rezervuje: je to on, kdo zákazníkovi slibuje termín.
    ('PARTS_SALES', 'Sales.Order.Reserve'),
    ('PARTS_SALES', 'Sales.Order.CancelReservation'),
    ('PARTS_SALES', 'Inventory.Reservation.View'),
    -- Skladník rezervace vidí (musí vědět, co nesmí vydat jinam) a umí je zrušit,
    -- protože rozhodnutí "tenhle kus jde jinam" padá u regálu.
    ('WAREHOUSE', 'Sales.Order.Reserve'),
    ('WAREHOUSE', 'Sales.Order.CancelReservation'),
    ('WAREHOUSE', 'Inventory.Reservation.View')
) AS source (Role_Code, Permission_Code)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Role_Permission existing
    WHERE existing.Role_Code = source.Role_Code
      AND existing.Permission_Code = source.Permission_Code);
GO

-- ============================================================================
-- 4. Dlaždice v Setupu
-- ============================================================================

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('RESERVATIONS', N'Sklad', N'Rezervace - přehled',
     N'Záznamy rezervací, dostupnost položky a test rezervování na řádku objednávky.',
     'Reservations', 'Index', 650, 'Inventory.Reservation.View')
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

SELECT Code, Area, Description FROM dbo.Permission WHERE Code IN
    ('Sales.Order.Reserve', 'Sales.Order.CancelReservation', 'Inventory.Reservation.View');
SELECT Role_Code, Permission_Code FROM dbo.Role_Permission
WHERE Permission_Code IN ('Sales.Order.Reserve', 'Sales.Order.CancelReservation', 'Inventory.Reservation.View')
ORDER BY Role_Code, Permission_Code;
SELECT Code, Area, Title FROM dbo.Setup_Item WHERE Code = 'RESERVATIONS';
GO
