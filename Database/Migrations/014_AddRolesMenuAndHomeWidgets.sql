USE [CARDIS_test];
GO

/*
    014_AddRolesMenuAndHomeWidgets.sql

    The application frame: roles, the menu those roles see, and the widgets a role's home
    page is built from - all configured in the DB rather than in code, so a role's menu can
    be changed on the "Role a menu" setup page without a deployment.

    New tables
      - Role                : the roles a user can hold (no login yet - the role is picked
                              with a development-only switch stored in a cookie).
      - Menu_Item           : one navigable page, grouped by Group_Name. Route_Values carries
                              the route data a page needs beyond controller/action (the
                              document cards are one controller per family, told apart by
                              documentType), and Icon the Bootstrap Icons class.
      - Role_Menu_Item      : which role sees which item. A user's menu is the union over
                              their roles.
      - Home_Widget         : a block of the home feed, in category Nakup / Prodej / Servis.
      - Role_Home_Widget    : which widgets a role's home page shows, in which order.

    New column
      - Sales_Invoice_Header.Promised_Delivery_Date: when the customer was promised the
        goods. The purchase side already has Expected_Receipt_Date (013); the sales side had
        no date to be late against, which the parts seller's home page needs.

    Only CREATE / ALTER, guarded INSERT and label updates - nothing is dropped or deleted. The
    script can be run as often as needed: the three catalogue tables (Role, Menu_Item,
    Home_Widget) are owned by it, so a re-run also refreshes their captions, icons and order,
    while the two assignment tables are insert-only - what was changed on the "Role a menu"
    page survives a re-run.

    Run it with sqlcmd -f 65001: it contains Czech captions and is saved as UTF-8.

    Seeded menu items are only those that have a controller and action in this project today.
    Nothing is seeded for the Účetnictví group - there is no accounting page yet.

    Running it elsewhere: change the USE above to the target database.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- 1. Tables
-- ============================================================================

IF OBJECT_ID(N'dbo.Role', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.[Role]
    (
        Code        NVARCHAR(30) NOT NULL PRIMARY KEY,
        Description NVARCHAR(100) NULL
    );
END;

IF OBJECT_ID(N'dbo.Menu_Item', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Menu_Item
    (
        Code         NVARCHAR(30) NOT NULL PRIMARY KEY,
        Group_Name   NVARCHAR(50) NULL,
        Title        NVARCHAR(50) NULL,
        Controller   NVARCHAR(50) NULL,
        Action       NVARCHAR(50) NULL,
        Route_Values NVARCHAR(200) NULL,
        Icon         NVARCHAR(50) NULL,
        Sort_Order   INT NOT NULL CONSTRAINT DF_MenuItem_SortOrder DEFAULT (0)
    );
END;

IF OBJECT_ID(N'dbo.Role_Menu_Item', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Role_Menu_Item
    (
        Role_Code      NVARCHAR(30) NOT NULL,
        Menu_Item_Code NVARCHAR(30) NOT NULL,
        CONSTRAINT PK_Role_Menu_Item PRIMARY KEY (Role_Code, Menu_Item_Code),
        CONSTRAINT FK_RoleMenuItem_Role FOREIGN KEY (Role_Code) REFERENCES dbo.[Role] (Code),
        CONSTRAINT FK_RoleMenuItem_MenuItem FOREIGN KEY (Menu_Item_Code) REFERENCES dbo.Menu_Item (Code)
    );
END;

IF OBJECT_ID(N'dbo.Home_Widget', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Home_Widget
    (
        Code       NVARCHAR(30) NOT NULL PRIMARY KEY,
        Title      NVARCHAR(100) NULL,
        Category   NVARCHAR(10) NULL,
        Sort_Order INT NOT NULL CONSTRAINT DF_HomeWidget_SortOrder DEFAULT (0)
    );
END;

IF OBJECT_ID(N'dbo.Role_Home_Widget', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Role_Home_Widget
    (
        Role_Code   NVARCHAR(30) NOT NULL,
        Widget_Code NVARCHAR(30) NOT NULL,
        Sort_Order  INT NOT NULL CONSTRAINT DF_RoleHomeWidget_SortOrder DEFAULT (0),
        CONSTRAINT PK_Role_Home_Widget PRIMARY KEY (Role_Code, Widget_Code),
        CONSTRAINT FK_RoleHomeWidget_Role FOREIGN KEY (Role_Code) REFERENCES dbo.[Role] (Code),
        CONSTRAINT FK_RoleHomeWidget_Widget FOREIGN KEY (Widget_Code) REFERENCES dbo.Home_Widget (Code)
    );
END;

-- ============================================================================
-- 2. The sales side needs a date it can be late against
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Promised_Delivery_Date')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Header ADD Promised_Delivery_Date DATE NULL;
END;

COMMIT TRANSACTION;
GO

-- ============================================================================
-- 3. Roles
-- ============================================================================

MERGE dbo.[Role] AS target
USING (VALUES
    ('PARTS_SALES',     N'Prodejce dílů'),
    ('WAREHOUSE',       N'Skladník'),
    ('VEHICLE_SALES',   N'Prodejce vozidel'),
    ('SERVICE_ADVISOR', N'Servisní poradce'),
    ('MECHANIC',        N'Mechanik'),
    ('ACCOUNTANT',      N'Účetní'),
    ('MANAGER',         N'Vedoucí'),
    ('ADMIN',           N'Administrátor')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN MATCHED AND ISNULL(target.Description, N'') <> ISNULL(source.Description, N'') THEN
    UPDATE SET Description = source.Description
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description) VALUES (source.Code, source.Description);
GO

-- ============================================================================
-- 4. Menu items - only pages that exist in the project
-- ============================================================================

MERGE dbo.Menu_Item AS target
USING (VALUES
    -- Sklad
    ('PARTS_SEARCH',       N'Sklad',      N'Hledat díl',            'Parts',               'Search', NULL,                          'bi-search',             110),
    ('GOODS_RECEIPT',      N'Sklad',      N'Příjem zboží',          'GoodsReceipt',        'Index',  NULL,                          'bi-box-arrow-in-down',  120),
    ('PURCH_RECEIPTS',     N'Sklad',      N'Příjmy (archiv)',       'PurchaseReceipts',    'Index',  NULL,                          'bi-inboxes',            130),
    -- Prodej
    ('SALES_QUOTE',        N'Prodej',     N'Nabídky',               'SalesInvoiceHeaders', 'Index',  'documentType=Quote',          'bi-file-earmark-text',  210),
    ('SALES_ORDER',        N'Prodej',     N'Objednávky',            'SalesInvoiceHeaders', 'Index',  'documentType=Order',          'bi-cart-check',         220),
    ('SALES_INVOICE',      N'Prodej',     N'Faktury',               'SalesInvoiceHeaders', 'Index',  'documentType=Invoice',        'bi-receipt',            230),
    ('SALES_CREDIT_MEMO',  N'Prodej',     N'Dobropisy',             'SalesInvoiceHeaders', 'Index',  'documentType=Credit Memo',    'bi-arrow-return-left',  240),
    -- Nákup
    ('PURCH_QUOTE',        N'Nákup',      N'Nabídky',               'PurchaseHeaders',     'Index',  'documentType=Quote',          'bi-file-earmark-text',  310),
    ('PURCH_ORDER',        N'Nákup',      N'Objednávky',            'PurchaseHeaders',     'Index',  'documentType=Order',          'bi-cart-plus',          320),
    ('PURCH_INVOICE',      N'Nákup',      N'Faktury',               'PurchaseHeaders',     'Index',  'documentType=Invoice',        'bi-receipt-cutoff',     330),
    ('PURCH_CREDIT_MEMO',  N'Nákup',      N'Dobropisy',             'PurchaseHeaders',     'Index',  'documentType=Credit Memo',    'bi-arrow-return-right', 340),
    -- Vozidla
    ('VEHICLES',           N'Vozidla',    N'Vozidla',               'Vehicles',            'Index',  NULL,                          'bi-car-front',          410),
    ('VEHICLE_PURCHASE',   N'Vozidla',    N'Nákup vozidla',         'VehiclePurchase',     'New',    NULL,                          'bi-truck',              420),
    ('VEHICLE_SALES_PAGE', N'Vozidla',    N'Prodej vozidla',        'VehicleSales',        'New',    NULL,                          'bi-cash-coin',          430),
    -- Kartotéky
    ('CUSTOMERS',          N'Kartotéky',  N'Zákazníci',             'Customers',           'Index',  NULL,                          'bi-people',             510),
    ('VENDORS',            N'Kartotéky',  N'Dodavatelé',            'Vendors',             'Index',  NULL,                          'bi-building',           520),
    ('MAKES',              N'Kartotéky',  N'Značky',                'Makes',               'Index',  NULL,                          'bi-tags',               530),
    -- Servis
    ('SERVICE_QUOTE',      N'Servis',     N'Nabídky',               'ServiceHeaders',      'Index',  'documentType=Quote',          'bi-file-earmark-text',  560),
    ('SERVICE_ORDER',      N'Servis',     N'Zakázky',               'ServiceHeaders',      'Index',  'documentType=Order',          'bi-wrench-adjustable',  570),
    ('SERVICE_INVOICE',    N'Servis',     N'Faktury',               'ServiceHeaders',      'Index',  'documentType=Invoice',        'bi-receipt',            580),
    ('SERVICE_CREDIT_MEMO',N'Servis',     N'Dobropisy',             'ServiceHeaders',      'Index',  'documentType=Credit Memo',    'bi-arrow-return-left',  590),
    -- Setup
    ('SETUP',              NULL,          N'Setup',                 'Setup',               'Index',  NULL,                          'bi-gear',               710),
    ('NO_SERIES',          N'Setup',      N'Číselné řady',          'NumberSeries',        'Index',  NULL,                          'bi-123',                720),
    ('NO_SERIES_SETUP',    N'Setup',      N'Nastavení číselných řad','NoSeriesSetup',      'Index',  NULL,                          'bi-sliders',            730),
    ('ROLE_MENU',          N'Setup',      N'Role a menu',           'RoleMenu',            'Index',  NULL,                          'bi-person-badge',       740)
) AS source (Code, Group_Name, Title, Controller, Action, Route_Values, Icon, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Group_Name = source.Group_Name,
               Title = source.Title,
               Controller = source.Controller,
               Action = source.Action,
               Route_Values = source.Route_Values,
               Icon = source.Icon,
               Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Group_Name, Title, Controller, Action, Route_Values, Icon, Sort_Order)
    VALUES (source.Code, source.Group_Name, source.Title, source.Controller, source.Action,
            source.Route_Values, source.Icon, source.Sort_Order);
GO

-- ============================================================================
-- 5. Who sees what
--    ADMIN: everything. MANAGER: everything but Setup. The rest as specified.
-- ============================================================================

INSERT INTO dbo.Role_Menu_Item (Role_Code, Menu_Item_Code)
SELECT 'ADMIN', m.Code
FROM dbo.Menu_Item m
WHERE NOT EXISTS (SELECT 1 FROM dbo.Role_Menu_Item r WHERE r.Role_Code = 'ADMIN' AND r.Menu_Item_Code = m.Code);

INSERT INTO dbo.Role_Menu_Item (Role_Code, Menu_Item_Code)
SELECT 'MANAGER', m.Code
FROM dbo.Menu_Item m
WHERE m.Group_Name <> N'Setup'
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Menu_Item r WHERE r.Role_Code = 'MANAGER' AND r.Menu_Item_Code = m.Code);

INSERT INTO dbo.Role_Menu_Item (Role_Code, Menu_Item_Code)
SELECT source.Role_Code, source.Menu_Item_Code
FROM (VALUES
    -- Prodejce dílů: Sklad (hledat, příjem), Prodej (nabídky/objednávky/faktury),
    -- Nákup (objednávky/faktury), Kartotéky (zákazníci, dodavatelé)
    ('PARTS_SALES', 'PARTS_SEARCH'),
    ('PARTS_SALES', 'GOODS_RECEIPT'),
    ('PARTS_SALES', 'SALES_QUOTE'),
    ('PARTS_SALES', 'SALES_ORDER'),
    ('PARTS_SALES', 'SALES_INVOICE'),
    ('PARTS_SALES', 'PURCH_ORDER'),
    ('PARTS_SALES', 'PURCH_INVOICE'),
    ('PARTS_SALES', 'CUSTOMERS'),
    ('PARTS_SALES', 'VENDORS'),
    -- Skladník: celý Sklad + nákupní objednávky (ke čtení)
    ('WAREHOUSE', 'PARTS_SEARCH'),
    ('WAREHOUSE', 'GOODS_RECEIPT'),
    ('WAREHOUSE', 'PURCH_RECEIPTS'),
    ('WAREHOUSE', 'PURCH_ORDER'),
    -- Prodejce vozidel: Vozidla, Prodej, Zákazníci
    ('VEHICLE_SALES', 'VEHICLES'),
    ('VEHICLE_SALES', 'VEHICLE_PURCHASE'),
    ('VEHICLE_SALES', 'VEHICLE_SALES_PAGE'),
    ('VEHICLE_SALES', 'SALES_QUOTE'),
    ('VEHICLE_SALES', 'SALES_ORDER'),
    ('VEHICLE_SALES', 'SALES_INVOICE'),
    ('VEHICLE_SALES', 'SALES_CREDIT_MEMO'),
    ('VEHICLE_SALES', 'CUSTOMERS'),
    -- Účetní: faktury a dobropisy obou stran, zákazníci, dodavatelé
    ('ACCOUNTANT', 'PURCH_INVOICE'),
    ('ACCOUNTANT', 'PURCH_CREDIT_MEMO'),
    ('ACCOUNTANT', 'SALES_INVOICE'),
    ('ACCOUNTANT', 'SALES_CREDIT_MEMO'),
    ('ACCOUNTANT', 'CUSTOMERS'),
    ('ACCOUNTANT', 'VENDORS'),
    -- Servisní poradce: zákazníci, vozidla a servisní doklady (modul už existuje)
    ('SERVICE_ADVISOR', 'CUSTOMERS'),
    ('SERVICE_ADVISOR', 'VEHICLES'),
    ('SERVICE_ADVISOR', 'SERVICE_QUOTE'),
    ('SERVICE_ADVISOR', 'SERVICE_ORDER'),
    ('SERVICE_ADVISOR', 'SERVICE_INVOICE'),
    ('SERVICE_ADVISOR', 'SERVICE_CREDIT_MEMO'),
    -- Mechanik: zákazníci a vozidla
    ('MECHANIC', 'CUSTOMERS'),
    ('MECHANIC', 'VEHICLES')
) AS source (Role_Code, Menu_Item_Code)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Role_Menu_Item r
    WHERE r.Role_Code = source.Role_Code AND r.Menu_Item_Code = source.Menu_Item_Code);
GO

-- ============================================================================
-- 6. Home widgets - registered for the parts seller; other roles get a plain welcome
-- ============================================================================

MERGE dbo.Home_Widget AS target
USING (VALUES
    ('PURCH_AWAITING_RECEIPT', N'Čeká na příjem',      'Nakup',  10),
    ('PURCH_RECEIVED',         N'Přijato',             'Nakup',  20),
    ('PURCH_OVERDUE',          N'Po termínu - příjem', 'Nakup',  30),
    ('SALES_READY',            N'K vydání',            'Prodej', 10),
    ('SALES_WAITING',          N'Čeká na zboží',       'Prodej', 20),
    ('SALES_OVERDUE',          N'Po termínu - dodání', 'Prodej', 30),
    ('SERVICE_PLACEHOLDER',    N'Servis',              'Servis', 10)
) AS source (Code, Title, Category, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Title = source.Title,
               Category = source.Category,
               Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Title, Category, Sort_Order)
    VALUES (source.Code, source.Title, source.Category, source.Sort_Order);
GO

INSERT INTO dbo.Role_Home_Widget (Role_Code, Widget_Code, Sort_Order)
SELECT 'PARTS_SALES', w.Code, w.Sort_Order
FROM dbo.Home_Widget w
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Role_Home_Widget r
    WHERE r.Role_Code = 'PARTS_SALES' AND r.Widget_Code = w.Code);
GO
