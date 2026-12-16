USE [CARDIS_test];
GO

-- ============================================================================
-- 031 - Mazání karet, dokladů a řádků
--
-- 1. Deletion_Log - kdo co kdy smazal (bez cizích klíčů, jako zbytek databáze)
-- 2. Chybějící oprávnění .Delete pro karty kartoték a servisní doklady
-- 3. Přiřazení rolím
--
-- Skript je idempotentní: druhý běh nic nezmění.
-- ============================================================================

-- ----------------------------------------------------------------------------
-- 1. Deletion_Log
-- ----------------------------------------------------------------------------

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Deletion_Log')
BEGIN
    CREATE TABLE dbo.Deletion_Log
    (
        Id            int IDENTITY(1,1) NOT NULL,
        Entity_Type   nvarchar(30)  NOT NULL,
        Entity_Key    nvarchar(60)  NOT NULL,
        Description   nvarchar(200) NULL,
        Deleted_By    nvarchar(50)  NULL,
        Deleted_Date  datetime2     NOT NULL,
        CONSTRAINT PK_Deletion_Log PRIMARY KEY CLUSTERED (Id)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Deletion_Log_Entity')
BEGIN
    CREATE INDEX IX_Deletion_Log_Entity
        ON dbo.Deletion_Log (Entity_Type, Entity_Key);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Deletion_Log_Date')
BEGIN
    CREATE INDEX IX_Deletion_Log_Date
        ON dbo.Deletion_Log (Deleted_Date DESC);
END
GO

-- ----------------------------------------------------------------------------
-- 2. Oprávnění
--
-- Stávající .Delete kódy popisovaly "mazání řádků", protože tlačítko Smazat
-- na kartě dokladu nebylo. Teď jde o doklad i jeho řádky, tak to popis říká.
-- ----------------------------------------------------------------------------

MERGE dbo.Permission AS target
USING (VALUES
    -- Servisní doklady: smazání řádku servisní nabídky a zakázky dosud nešlo
    -- provést vůbec, protože kód, na který se akce ptá, v číselníku nebyl.
    ('Service.Quote.Delete',    N'Servis',    N'Servisní nabídky - mazání dokladu a řádků',     313),
    ('Service.Order.Delete',    N'Servis',    N'Servisní zakázky - mazání dokladu a řádků',     323),
    ('Vehicles.Delete',         N'Vozidla',   N'Vozidla - mazání karty',                        412),
    ('Customers.Delete',        N'Kartotéky', N'Zákazníci - mazání karty',                      512),
    ('Vendors.Delete',          N'Kartotéky', N'Dodavatelé - mazání karty',                     522),
    ('Master.Item.Delete',      N'Kartotéky', N'Karta zboží - mazání karty',                    534),
    -- Popisy stávajících kódů: nově kryjí i smazání celého dokladu.
    ('Sales.Quote.Delete',      N'Prodej',    N'Prodejní nabídky - mazání dokladu a řádků',     113),
    ('Sales.Order.Delete',      N'Prodej',    N'Prodejní objednávky - mazání dokladu a řádků',  123),
    ('Sales.Invoice.Delete',    N'Prodej',    N'Prodejní faktury - mazání dokladu a řádků',     133),
    ('Sales.CreditMemo.Delete', N'Prodej',    N'Prodejní dobropisy - mazání dokladu a řádků',   143),
    ('Purchase.Quote.Delete',   N'Nákup',     N'Nákupní nabídky - mazání dokladu a řádků',      213),
    ('Purchase.Order.Delete',   N'Nákup',     N'Nákupní objednávky - mazání dokladu a řádků',   222),
    ('Purchase.Invoice.Delete', N'Nákup',     N'Nákupní faktury - mazání dokladu a řádků',      233),
    ('Purchase.CreditMemo.Delete', N'Nákup',  N'Nákupní dobropisy - mazání dokladu a řádků',    243),
    ('Service.Invoice.Delete',  N'Servis',    N'Servisní faktury - mazání dokladu a řádků',     333),
    ('Service.CreditMemo.Delete', N'Servis',  N'Servisní dobropisy - mazání dokladu a řádků',   343)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
GO

-- ----------------------------------------------------------------------------
-- 3. Role
-- ----------------------------------------------------------------------------

-- Správce má vždy všechno - stejný blanket INSERT jako v 016, aby nová práva
-- nevypadla.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);
GO

INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT source.Role_Code, source.Permission_Code
FROM (VALUES
    -- Vedoucí: dokladová i kartotéční. Je to on, kdo rozhoduje, že rozdělaný
    -- doklad nebo založená karta byly omyl.
    ('MANAGER', 'Sales.Quote.Delete'),
    ('MANAGER', 'Sales.Order.Delete'),
    ('MANAGER', 'Sales.Invoice.Delete'),
    ('MANAGER', 'Sales.CreditMemo.Delete'),
    ('MANAGER', 'Purchase.Quote.Delete'),
    ('MANAGER', 'Purchase.Order.Delete'),
    ('MANAGER', 'Purchase.Invoice.Delete'),
    ('MANAGER', 'Purchase.CreditMemo.Delete'),
    ('MANAGER', 'Service.Quote.Delete'),
    ('MANAGER', 'Service.Order.Delete'),
    ('MANAGER', 'Service.Invoice.Delete'),
    ('MANAGER', 'Service.CreditMemo.Delete'),
    ('MANAGER', 'Customers.Delete'),
    ('MANAGER', 'Vendors.Delete'),
    ('MANAGER', 'Master.Item.Delete'),
    ('MANAGER', 'Vehicles.Delete'),

    -- Prodejce dílů: jen doklady své agendy - prodej dílů a objednávání dílů.
    -- Karty nemaže; zákazníka ani zboží nezakládá sám od sebe natolik, aby ho
    -- měl i rušit.
    ('PARTS_SALES', 'Sales.Quote.Delete'),
    ('PARTS_SALES', 'Sales.Order.Delete'),
    ('PARTS_SALES', 'Sales.Invoice.Delete'),
    ('PARTS_SALES', 'Sales.CreditMemo.Delete'),
    ('PARTS_SALES', 'Purchase.Quote.Delete'),
    ('PARTS_SALES', 'Purchase.Order.Delete'),

    -- Skladník: nákupní doklady, které sám zakládá ze sešitu požadavků.
    ('WAREHOUSE', 'Purchase.Quote.Delete'),
    ('WAREHOUSE', 'Purchase.Order.Delete'),

    -- Servisní poradce: servisní doklady, které píše.
    ('SERVICE_ADVISOR', 'Service.Quote.Delete'),
    ('SERVICE_ADVISOR', 'Service.Order.Delete'),

    -- Prodejce vozidel: prodejní doklady vozidel jdou po prodejní kartě.
    ('VEHICLE_SALES', 'Sales.Quote.Delete'),
    ('VEHICLE_SALES', 'Sales.Order.Delete'),
    ('VEHICLE_SALES', 'Sales.Invoice.Delete')
) AS source (Role_Code, Permission_Code)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Role_Permission existing
    WHERE existing.Role_Code = source.Role_Code
      AND existing.Permission_Code = source.Permission_Code);
GO

PRINT '031 hotovo.';

-- ----------------------------------------------------------------------------
-- 4. Indexy pro kontrolu použití
--
-- Kontrola se ptá na každou kartu při jejím otevření. Bez indexu znamenala
-- otázka "je tenhle dodavatel u nějakého zboží v katalogu?" scan 50 tisíc řádků
-- (měřeno 133 ms); s indexem je to seek.
-- ----------------------------------------------------------------------------

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Master_Vendor')
BEGIN
    CREATE INDEX IX_Item_Master_Vendor ON dbo.Item_Master (Vendor_No) INCLUDE (No_);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Vendor')
BEGIN
    CREATE INDEX IX_Item_Vendor ON dbo.Item (Vendor_No) INCLUDE (Code);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Make')
BEGIN
    CREATE INDEX IX_Item_Make ON dbo.Item (Make_Code) INCLUDE (Code);
END
GO

PRINT '031 indexy hotovo.';
