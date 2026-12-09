USE [CARDIS_test];
GO

/*
    016_AddUsersRolesAndPermissions.sql

    Real sign-in and fine-grained rights, replacing the development role switch.

    ASP.NET Core Identity tables (AspNetUsers and friends) are created by hand here, the same
    way as every other table in this project - the columns and indexes match what EF Core's
    Identity stores expect, plus the CARDIS columns on the user (Full_Name, Branch_ID,
    Salesperson_Code, Is_Active, Must_Change_Password). Identity is used only for users and
    passwords: there are no AspNetRoles, roles and rights are the CARDIS tables below.

    New tables
      - User_Location    : which locations a user may work with and which one is the default.
                           Every active user needs at least one and exactly one default - the
                           application enforces that when saving.
      - User_Role        : a user can hold several roles.
      - Permission       : the catalogue, codes shaped Area.Document.Action.
      - Role_Permission  : what a role may do.
      - User_Permission  : per-user exception, Is_Granted = 0 denies even when a role grants.
      - Audit_Log        : sign-ins and changes to users, roles and rights.

    New columns
      - Menu_Item.Required_Permission  : the menu draws the item only for users who have it.
      - Setup_Item.Required_Permission : same for the tiles of the Setup hub.

    No password is stored here: the administrator is created on first start from
    configuration (Seed:AdminLogin / Seed:AdminPassword), hashed by Identity.

    Role_Menu_Item stays in place but is no longer read - the menu is driven by permissions
    now. Nothing is dropped or deleted; the script can be run as often as needed.

    Run it with sqlcmd -f 65001: it contains Czech captions and is saved as UTF-8.
*/

-- The unique index on NormalizedUserName is filtered, which SQL Server only allows with
-- QUOTED_IDENTIFIER ON; sqlcmd starts with it OFF, so the script sets it itself.
SET QUOTED_IDENTIFIER ON;
GO

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- 1. Identity: users and passwords
-- ============================================================================

IF OBJECT_ID(N'dbo.AspNetUsers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AspNetUsers
    (
        Id                     NVARCHAR(450) NOT NULL CONSTRAINT PK_AspNetUsers PRIMARY KEY,
        UserName               NVARCHAR(256) NULL,
        NormalizedUserName     NVARCHAR(256) NULL,
        Email                  NVARCHAR(256) NULL,
        NormalizedEmail        NVARCHAR(256) NULL,
        EmailConfirmed         BIT NOT NULL,
        PasswordHash           NVARCHAR(MAX) NULL,
        SecurityStamp          NVARCHAR(MAX) NULL,
        ConcurrencyStamp       NVARCHAR(MAX) NULL,
        PhoneNumber            NVARCHAR(MAX) NULL,
        PhoneNumberConfirmed   BIT NOT NULL,
        TwoFactorEnabled       BIT NOT NULL,
        LockoutEnd             DATETIMEOFFSET(7) NULL,
        LockoutEnabled         BIT NOT NULL,
        AccessFailedCount      INT NOT NULL,
        -- CARDIS columns
        Full_Name              NVARCHAR(100) NULL,
        Branch_ID              UNIQUEIDENTIFIER NULL,
        Salesperson_Code       NVARCHAR(20) NULL,
        Is_Active              BIT NOT NULL CONSTRAINT DF_AspNetUsers_IsActive DEFAULT (1),
        Must_Change_Password   BIT NOT NULL CONSTRAINT DF_AspNetUsers_MustChangePassword DEFAULT (0)
    );

    CREATE UNIQUE INDEX UserNameIndex ON dbo.AspNetUsers (NormalizedUserName) WHERE NormalizedUserName IS NOT NULL;
    CREATE INDEX EmailIndex ON dbo.AspNetUsers (NormalizedEmail);
END;

IF OBJECT_ID(N'dbo.AspNetUserClaims', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AspNetUserClaims
    (
        Id         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AspNetUserClaims PRIMARY KEY,
        UserId     NVARCHAR(450) NOT NULL,
        ClaimType  NVARCHAR(MAX) NULL,
        ClaimValue NVARCHAR(MAX) NULL,
        CONSTRAINT FK_AspNetUserClaims_AspNetUsers FOREIGN KEY (UserId) REFERENCES dbo.AspNetUsers (Id) ON DELETE CASCADE
    );

    CREATE INDEX IX_AspNetUserClaims_UserId ON dbo.AspNetUserClaims (UserId);
END;

-- Kept for the external sign-in that is prepared for but not implemented yet.
IF OBJECT_ID(N'dbo.AspNetUserLogins', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AspNetUserLogins
    (
        LoginProvider       NVARCHAR(450) NOT NULL,
        ProviderKey         NVARCHAR(450) NOT NULL,
        ProviderDisplayName NVARCHAR(MAX) NULL,
        UserId              NVARCHAR(450) NOT NULL,
        CONSTRAINT PK_AspNetUserLogins PRIMARY KEY (LoginProvider, ProviderKey),
        CONSTRAINT FK_AspNetUserLogins_AspNetUsers FOREIGN KEY (UserId) REFERENCES dbo.AspNetUsers (Id) ON DELETE CASCADE
    );

    CREATE INDEX IX_AspNetUserLogins_UserId ON dbo.AspNetUserLogins (UserId);
END;

IF OBJECT_ID(N'dbo.AspNetUserTokens', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AspNetUserTokens
    (
        UserId        NVARCHAR(450) NOT NULL,
        LoginProvider NVARCHAR(450) NOT NULL,
        Name          NVARCHAR(450) NOT NULL,
        Value         NVARCHAR(MAX) NULL,
        CONSTRAINT PK_AspNetUserTokens PRIMARY KEY (UserId, LoginProvider, Name),
        CONSTRAINT FK_AspNetUserTokens_AspNetUsers FOREIGN KEY (UserId) REFERENCES dbo.AspNetUsers (Id) ON DELETE CASCADE
    );
END;

-- ============================================================================
-- 2. CARDIS: locations, roles, rights
-- ============================================================================

IF OBJECT_ID(N'dbo.User_Location', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.User_Location
    (
        User_Id       NVARCHAR(450) NOT NULL,
        Location_Code NVARCHAR(40) NOT NULL,
        Is_Default    BIT NOT NULL CONSTRAINT DF_UserLocation_IsDefault DEFAULT (0),
        CONSTRAINT PK_User_Location PRIMARY KEY (User_Id, Location_Code),
        CONSTRAINT FK_UserLocation_User FOREIGN KEY (User_Id) REFERENCES dbo.AspNetUsers (Id) ON DELETE CASCADE
    );
END;

IF OBJECT_ID(N'dbo.User_Role', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.User_Role
    (
        User_Id   NVARCHAR(450) NOT NULL,
        Role_Code NVARCHAR(30) NOT NULL,
        CONSTRAINT PK_User_Role PRIMARY KEY (User_Id, Role_Code),
        CONSTRAINT FK_UserRole_User FOREIGN KEY (User_Id) REFERENCES dbo.AspNetUsers (Id) ON DELETE CASCADE,
        CONSTRAINT FK_UserRole_Role FOREIGN KEY (Role_Code) REFERENCES dbo.[Role] (Code)
    );
END;

IF OBJECT_ID(N'dbo.Permission', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Permission
    (
        Code        NVARCHAR(60) NOT NULL CONSTRAINT PK_Permission PRIMARY KEY,
        Area        NVARCHAR(30) NULL,
        Description NVARCHAR(200) NULL,
        Sort_Order  INT NOT NULL CONSTRAINT DF_Permission_SortOrder DEFAULT (0)
    );
END;

IF OBJECT_ID(N'dbo.Role_Permission', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Role_Permission
    (
        Role_Code       NVARCHAR(30) NOT NULL,
        Permission_Code NVARCHAR(60) NOT NULL,
        CONSTRAINT PK_Role_Permission PRIMARY KEY (Role_Code, Permission_Code),
        CONSTRAINT FK_RolePermission_Role FOREIGN KEY (Role_Code) REFERENCES dbo.[Role] (Code),
        CONSTRAINT FK_RolePermission_Permission FOREIGN KEY (Permission_Code) REFERENCES dbo.Permission (Code)
    );
END;

-- Is_Granted = 0 is a deny and wins over anything a role grants.
IF OBJECT_ID(N'dbo.User_Permission', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.User_Permission
    (
        User_Id         NVARCHAR(450) NOT NULL,
        Permission_Code NVARCHAR(60) NOT NULL,
        Is_Granted      BIT NOT NULL CONSTRAINT DF_UserPermission_IsGranted DEFAULT (1),
        CONSTRAINT PK_User_Permission PRIMARY KEY (User_Id, Permission_Code),
        CONSTRAINT FK_UserPermission_User FOREIGN KEY (User_Id) REFERENCES dbo.AspNetUsers (Id) ON DELETE CASCADE,
        CONSTRAINT FK_UserPermission_Permission FOREIGN KEY (Permission_Code) REFERENCES dbo.Permission (Code)
    );
END;

IF OBJECT_ID(N'dbo.Audit_Log', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Audit_Log
    (
        Entry_No   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Audit_Log PRIMARY KEY,
        [Timestamp] DATETIME2 NOT NULL CONSTRAINT DF_AuditLog_Timestamp DEFAULT (SYSDATETIME()),
        User_Name  NVARCHAR(256) NULL,
        Entity     NVARCHAR(50) NULL,
        Entity_Key NVARCHAR(100) NULL,
        [Action]   NVARCHAR(50) NULL,
        Details    NVARCHAR(MAX) NULL
    );

    CREATE INDEX IX_Audit_Log_Timestamp ON dbo.Audit_Log ([Timestamp] DESC);
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Menu_Item') AND name = 'Required_Permission')
BEGIN
    ALTER TABLE dbo.Menu_Item ADD Required_Permission NVARCHAR(60) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Setup_Item') AND name = 'Required_Permission')
BEGIN
    ALTER TABLE dbo.Setup_Item ADD Required_Permission NVARCHAR(60) NULL;
END;

COMMIT TRANSACTION;
GO

-- ============================================================================
-- 3. The catalogue of rights - one row per thing a user can be allowed to do
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    -- Prodej
    ('Sales.Quote.View',        N'Prodej', N'Prodejní nabídky - zobrazení',            110),
    ('Sales.Quote.Edit',        N'Prodej', N'Prodejní nabídky - úpravy',               111),
    ('Sales.Quote.Delete',      N'Prodej', N'Prodejní nabídky - mazání řádků',         112),
    ('Sales.Order.View',        N'Prodej', N'Prodejní objednávky - zobrazení',         120),
    ('Sales.Order.Edit',        N'Prodej', N'Prodejní objednávky - úpravy',            121),
    ('Sales.Order.Post',        N'Prodej', N'Prodejní objednávky - účtovat (fakturovat)', 122),
    ('Sales.Order.Delete',      N'Prodej', N'Prodejní objednávky - mazání řádků',      123),
    ('Sales.Invoice.View',      N'Prodej', N'Prodejní faktury - zobrazení',            130),
    ('Sales.Invoice.Edit',      N'Prodej', N'Prodejní faktury - úpravy',               131),
    ('Sales.Invoice.Post',      N'Prodej', N'Prodejní faktury - zaúčtování',           132),
    ('Sales.Invoice.Delete',    N'Prodej', N'Prodejní faktury - mazání řádků',         133),
    ('Sales.CreditMemo.View',   N'Prodej', N'Prodejní dobropisy - zobrazení',          140),
    ('Sales.CreditMemo.Edit',   N'Prodej', N'Prodejní dobropisy - úpravy',             141),
    ('Sales.CreditMemo.Post',   N'Prodej', N'Prodejní dobropisy - zaúčtování',         142),
    ('Sales.CreditMemo.Delete', N'Prodej', N'Prodejní dobropisy - mazání řádků',       143),
    -- Nákup
    ('Purchase.Quote.View',        N'Nákup', N'Nákupní nabídky - zobrazení',           210),
    ('Purchase.Quote.Edit',        N'Nákup', N'Nákupní nabídky - úpravy',              211),
    ('Purchase.Quote.Delete',      N'Nákup', N'Nákupní nabídky - mazání řádků',        212),
    ('Purchase.Order.View',        N'Nákup', N'Nákupní objednávky - zobrazení',        220),
    ('Purchase.Order.Edit',        N'Nákup', N'Nákupní objednávky - úpravy',           221),
    ('Purchase.Order.Delete',      N'Nákup', N'Nákupní objednávky - mazání řádků',     222),
    ('Purchase.Receipt.View',      N'Nákup', N'Příjmy zboží - zobrazení',              230),
    ('Purchase.Receipt.Post',      N'Nákup', N'Příjem zboží - zaúčtování na sklad',    231),
    ('Purchase.Invoice.View',      N'Nákup', N'Nákupní faktury - zobrazení',           240),
    ('Purchase.Invoice.Edit',      N'Nákup', N'Nákupní faktury - úpravy',              241),
    ('Purchase.Invoice.Post',      N'Nákup', N'Nákupní faktury - zaúčtování',          242),
    ('Purchase.Invoice.Delete',    N'Nákup', N'Nákupní faktury - mazání řádků',        243),
    ('Purchase.CreditMemo.View',   N'Nákup', N'Nákupní dobropisy - zobrazení',         250),
    ('Purchase.CreditMemo.Edit',   N'Nákup', N'Nákupní dobropisy - úpravy',            251),
    ('Purchase.CreditMemo.Post',   N'Nákup', N'Nákupní dobropisy - zaúčtování',        252),
    ('Purchase.CreditMemo.Delete', N'Nákup', N'Nákupní dobropisy - mazání řádků',      253),
    -- Servis
    ('Service.Quote.View',        N'Servis', N'Servisní nabídky - zobrazení',          310),
    ('Service.Quote.Edit',        N'Servis', N'Servisní nabídky - úpravy',             311),
    ('Service.Order.View',        N'Servis', N'Servisní zakázky - zobrazení',          320),
    ('Service.Order.Edit',        N'Servis', N'Servisní zakázky - úpravy',             321),
    ('Service.Invoice.View',      N'Servis', N'Servisní faktury - zobrazení',          330),
    ('Service.Invoice.Edit',      N'Servis', N'Servisní faktury - úpravy',             331),
    ('Service.Invoice.Post',      N'Servis', N'Servisní faktury - zaúčtování',         332),
    ('Service.Invoice.Delete',    N'Servis', N'Servisní faktury - mazání řádků',       333),
    ('Service.CreditMemo.View',   N'Servis', N'Servisní dobropisy - zobrazení',        340),
    ('Service.CreditMemo.Edit',   N'Servis', N'Servisní dobropisy - úpravy',           341),
    ('Service.CreditMemo.Post',   N'Servis', N'Servisní dobropisy - zaúčtování',       342),
    ('Service.CreditMemo.Delete', N'Servis', N'Servisní dobropisy - mazání řádků',     343),
    -- Vozidla
    ('Vehicles.View',          N'Vozidla', N'Vozidla - zobrazení',                     410),
    ('Vehicles.Edit',          N'Vozidla', N'Vozidla - úpravy',                        411),
    ('Vehicles.Purchase.Post', N'Vozidla', N'Nákup vozidla - zaúčtování',              420),
    ('Vehicles.Sale.Post',     N'Vozidla', N'Prodej vozidla - zaúčtování',             430),
    -- Kartotéky
    ('Customers.View', N'Kartotéky', N'Zákazníci - zobrazení', 510),
    ('Customers.Edit', N'Kartotéky', N'Zákazníci - úpravy',    511),
    ('Vendors.View',   N'Kartotéky', N'Dodavatelé - zobrazení', 520),
    ('Vendors.Edit',   N'Kartotéky', N'Dodavatelé - úpravy',    521),
    -- Sklad
    ('Inventory.View', N'Sklad', N'Sklad - hledání dílů a zásoby', 610),
    -- Setup (oblasti podle rozcestníku)
    ('Setup.View',            N'Setup', N'Rozcestník nastavení',                   710),
    ('Setup.General.View',    N'Setup', N'Nastavení Obecné - zobrazení',           720),
    ('Setup.General.Edit',    N'Setup', N'Nastavení Obecné - úpravy',              721),
    ('Setup.Accounting.View', N'Setup', N'Nastavení Účetnictví - zobrazení',       730),
    ('Setup.Accounting.Edit', N'Setup', N'Nastavení Účetnictví - úpravy',          731),
    ('Setup.Sales.View',      N'Setup', N'Nastavení Prodej - zobrazení',           740),
    ('Setup.Sales.Edit',      N'Setup', N'Nastavení Prodej - úpravy',              741),
    ('Setup.Purchase.View',   N'Setup', N'Nastavení Nákup - zobrazení',            750),
    ('Setup.Purchase.Edit',   N'Setup', N'Nastavení Nákup - úpravy',               751),
    ('Setup.Inventory.View',  N'Setup', N'Nastavení Sklad - zobrazení',            760),
    ('Setup.Inventory.Edit',  N'Setup', N'Nastavení Sklad - úpravy',               761),
    ('Setup.Vehicles.View',   N'Setup', N'Nastavení Vozidla - zobrazení',          770),
    ('Setup.Vehicles.Edit',   N'Setup', N'Nastavení Vozidla - úpravy',             771),
    ('Setup.System.View',     N'Setup', N'Nastavení Systém - zobrazení',           780),
    ('Setup.System.Edit',     N'Setup', N'Nastavení Systém - úpravy',              781),
    ('Setup.Users.Edit',      N'Setup', N'Správa uživatelů',                       790),
    ('Setup.Roles.Edit',      N'Setup', N'Role a práva - úpravy',                  791),
    -- Data
    ('Data.AllBranches', N'Data', N'Vidí data všech poboček', 810)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description, Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
GO

-- ============================================================================
-- 4. Which role may do what - the previous menu assignments turned into rights
-- ============================================================================

-- ADMIN může všechno.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);

-- MANAGER vidí všechno kromě nastavení, ale nic neúčtuje ani needituje.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'MANAGER', p.Code
FROM dbo.Permission p
WHERE (p.Code LIKE '%.View' OR p.Code = 'Data.AllBranches')
  AND p.Code NOT LIKE 'Setup.%'
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r WHERE r.Role_Code = 'MANAGER' AND r.Permission_Code = p.Code);

INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT source.Role_Code, source.Permission_Code
FROM (VALUES
    -- Prodejce dílů: sklad, příjem zboží, prodej (účtuje) a nákupní doklady bez účtování
    ('PARTS_SALES', 'Inventory.View'),
    ('PARTS_SALES', 'Purchase.Receipt.View'),
    ('PARTS_SALES', 'Purchase.Receipt.Post'),
    ('PARTS_SALES', 'Sales.Quote.View'),
    ('PARTS_SALES', 'Sales.Quote.Edit'),
    ('PARTS_SALES', 'Sales.Quote.Delete'),
    ('PARTS_SALES', 'Sales.Order.View'),
    ('PARTS_SALES', 'Sales.Order.Edit'),
    ('PARTS_SALES', 'Sales.Order.Post'),
    ('PARTS_SALES', 'Sales.Order.Delete'),
    ('PARTS_SALES', 'Sales.Invoice.View'),
    ('PARTS_SALES', 'Sales.Invoice.Edit'),
    ('PARTS_SALES', 'Sales.Invoice.Post'),
    ('PARTS_SALES', 'Sales.Invoice.Delete'),
    ('PARTS_SALES', 'Purchase.Order.View'),
    ('PARTS_SALES', 'Purchase.Order.Edit'),
    ('PARTS_SALES', 'Purchase.Order.Delete'),
    ('PARTS_SALES', 'Purchase.Invoice.View'),
    ('PARTS_SALES', 'Purchase.Invoice.Edit'),
    ('PARTS_SALES', 'Customers.View'),
    ('PARTS_SALES', 'Customers.Edit'),
    ('PARTS_SALES', 'Vendors.View'),
    -- Skladník: sklad a příjmy, nákupní objednávky jen ke čtení
    ('WAREHOUSE', 'Inventory.View'),
    ('WAREHOUSE', 'Purchase.Receipt.View'),
    ('WAREHOUSE', 'Purchase.Order.View'),
    -- Prodejce vozidel: vozidla a prodejní doklady, zákazníci
    ('VEHICLE_SALES', 'Vehicles.View'),
    ('VEHICLE_SALES', 'Vehicles.Edit'),
    ('VEHICLE_SALES', 'Vehicles.Purchase.Post'),
    ('VEHICLE_SALES', 'Vehicles.Sale.Post'),
    ('VEHICLE_SALES', 'Sales.Quote.View'),
    ('VEHICLE_SALES', 'Sales.Quote.Edit'),
    ('VEHICLE_SALES', 'Sales.Order.View'),
    ('VEHICLE_SALES', 'Sales.Order.Edit'),
    ('VEHICLE_SALES', 'Sales.Invoice.View'),
    ('VEHICLE_SALES', 'Sales.Invoice.Edit'),
    ('VEHICLE_SALES', 'Sales.CreditMemo.View'),
    ('VEHICLE_SALES', 'Sales.CreditMemo.Edit'),
    ('VEHICLE_SALES', 'Customers.View'),
    ('VEHICLE_SALES', 'Customers.Edit'),
    -- Účetní: faktury a dobropisy obou stran včetně účtování, kartotéky
    ('ACCOUNTANT', 'Sales.Invoice.View'),
    ('ACCOUNTANT', 'Sales.Invoice.Edit'),
    ('ACCOUNTANT', 'Sales.Invoice.Post'),
    ('ACCOUNTANT', 'Sales.Invoice.Delete'),
    ('ACCOUNTANT', 'Sales.CreditMemo.View'),
    ('ACCOUNTANT', 'Sales.CreditMemo.Edit'),
    ('ACCOUNTANT', 'Sales.CreditMemo.Post'),
    ('ACCOUNTANT', 'Sales.CreditMemo.Delete'),
    ('ACCOUNTANT', 'Sales.Order.View'),
    ('ACCOUNTANT', 'Sales.Order.Post'),
    ('ACCOUNTANT', 'Purchase.Invoice.View'),
    ('ACCOUNTANT', 'Purchase.Invoice.Edit'),
    ('ACCOUNTANT', 'Purchase.Invoice.Post'),
    ('ACCOUNTANT', 'Purchase.Invoice.Delete'),
    ('ACCOUNTANT', 'Purchase.CreditMemo.View'),
    ('ACCOUNTANT', 'Purchase.CreditMemo.Edit'),
    ('ACCOUNTANT', 'Purchase.CreditMemo.Post'),
    ('ACCOUNTANT', 'Purchase.CreditMemo.Delete'),
    ('ACCOUNTANT', 'Purchase.Receipt.View'),
    ('ACCOUNTANT', 'Purchase.Receipt.Post'),
    ('ACCOUNTANT', 'Service.Invoice.View'),
    ('ACCOUNTANT', 'Service.Invoice.Post'),
    ('ACCOUNTANT', 'Service.CreditMemo.View'),
    ('ACCOUNTANT', 'Service.CreditMemo.Post'),
    ('ACCOUNTANT', 'Customers.View'),
    ('ACCOUNTANT', 'Customers.Edit'),
    ('ACCOUNTANT', 'Vendors.View'),
    ('ACCOUNTANT', 'Vendors.Edit'),
    -- Servisní poradce: zákazníci, vozidla a servisní doklady
    ('SERVICE_ADVISOR', 'Customers.View'),
    ('SERVICE_ADVISOR', 'Customers.Edit'),
    ('SERVICE_ADVISOR', 'Vehicles.View'),
    ('SERVICE_ADVISOR', 'Vehicles.Edit'),
    ('SERVICE_ADVISOR', 'Service.Quote.View'),
    ('SERVICE_ADVISOR', 'Service.Quote.Edit'),
    ('SERVICE_ADVISOR', 'Service.Order.View'),
    ('SERVICE_ADVISOR', 'Service.Order.Edit'),
    ('SERVICE_ADVISOR', 'Service.Invoice.View'),
    ('SERVICE_ADVISOR', 'Service.Invoice.Edit'),
    ('SERVICE_ADVISOR', 'Service.CreditMemo.View'),
    ('SERVICE_ADVISOR', 'Service.CreditMemo.Edit'),
    -- Mechanik: zákazníci a vozidla ke čtení
    ('MECHANIC', 'Customers.View'),
    ('MECHANIC', 'Vehicles.View')
) AS source (Role_Code, Permission_Code)
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.Role_Permission r
    WHERE r.Role_Code = source.Role_Code AND r.Permission_Code = source.Permission_Code);
GO

-- ============================================================================
-- 5. Menu a dlaždice Setupu se řídí právy
-- ============================================================================

UPDATE m
SET Required_Permission = v.Required_Permission
FROM dbo.Menu_Item m
JOIN (VALUES
    ('PARTS_SEARCH',        'Inventory.View'),
    ('GOODS_RECEIPT',       'Purchase.Receipt.View'),
    ('PURCH_RECEIPTS',      'Purchase.Receipt.View'),
    ('SALES_QUOTE',         'Sales.Quote.View'),
    ('SALES_ORDER',         'Sales.Order.View'),
    ('SALES_INVOICE',       'Sales.Invoice.View'),
    ('SALES_CREDIT_MEMO',   'Sales.CreditMemo.View'),
    ('PURCH_QUOTE',         'Purchase.Quote.View'),
    ('PURCH_ORDER',         'Purchase.Order.View'),
    ('PURCH_INVOICE',       'Purchase.Invoice.View'),
    ('PURCH_CREDIT_MEMO',   'Purchase.CreditMemo.View'),
    ('VEHICLES',            'Vehicles.View'),
    ('VEHICLE_PURCHASE',    'Vehicles.Purchase.Post'),
    ('VEHICLE_SALES_PAGE',  'Vehicles.Sale.Post'),
    ('CUSTOMERS',           'Customers.View'),
    ('VENDORS',             'Vendors.View'),
    ('MAKES',               'Vehicles.View'),
    ('SERVICE_QUOTE',       'Service.Quote.View'),
    ('SERVICE_ORDER',       'Service.Order.View'),
    ('SERVICE_INVOICE',     'Service.Invoice.View'),
    ('SERVICE_CREDIT_MEMO', 'Service.CreditMemo.View'),
    ('SETUP',               'Setup.View'),
    ('NO_SERIES',           'Setup.General.View'),
    ('NO_SERIES_SETUP',     'Setup.General.View'),
    ('ROLE_MENU',           'Setup.Roles.Edit')
) AS v (Code, Required_Permission) ON v.Code = m.Code
WHERE ISNULL(m.Required_Permission, '') <> v.Required_Permission;

UPDATE s
SET Required_Permission = v.Required_Permission
FROM dbo.Setup_Item s
JOIN (VALUES
    ('NO_SERIES',       'Setup.General.View'),
    ('NO_SERIES_SETUP', 'Setup.General.View'),
    ('MAKES',           'Setup.Vehicles.View'),
    ('ROLE_MENU',       'Setup.Roles.Edit')
) AS v (Code, Required_Permission) ON v.Code = s.Code
WHERE ISNULL(s.Required_Permission, '') <> v.Required_Permission;
GO

-- "Role a menu" se mění na "Role a práva"; přibývá správa uživatelů a prohlížeč auditu.
UPDATE dbo.Setup_Item
SET Title = N'Role a práva',
    Description = N'Co která role smí - matice práv a rolí.',
    Controller = 'RolePermissions'
WHERE Code = 'ROLE_MENU';

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('USERS',     N'Systém', N'Uživatelé',   N'Přihlašovací účty, role, lokace a hesla.', 'Users',    'Index', 720, 'Setup.Users.Edit'),
    ('AUDIT_LOG', N'Systém', N'Log změn',    N'Přihlášení a změny uživatelů, rolí a práv.', 'AuditLog', 'Index', 730, 'Setup.System.View')
) AS source (Code, Area, Title, Description, Controller, Action, Sort_Order, Required_Permission)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Title = source.Title, Description = source.Description,
               Controller = source.Controller, Action = source.Action,
               Sort_Order = source.Sort_Order, Required_Permission = source.Required_Permission
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Title, Description, Controller, Action, Sort_Order, Required_Permission)
    VALUES (source.Code, source.Area, source.Title, source.Description, source.Controller,
            source.Action, source.Sort_Order, source.Required_Permission);
GO

SELECT 'permissions' AS What, COUNT(*) AS N FROM dbo.Permission
UNION ALL SELECT 'role_permissions', COUNT(*) FROM dbo.Role_Permission
UNION ALL SELECT 'menu_with_permission', COUNT(*) FROM dbo.Menu_Item WHERE Required_Permission IS NOT NULL
UNION ALL SELECT 'setup_tiles', COUNT(*) FROM dbo.Setup_Item;
GO
