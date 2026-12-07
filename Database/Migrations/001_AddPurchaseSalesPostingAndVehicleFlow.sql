/*
    001_AddPurchaseSalesPostingAndVehicleFlow.sql

    Adds the DB objects needed for:
      - Purchase/Sales invoice posting to GL (GL_Entry, Posted_* tables, Vendor_posting_group, Labor)
      - Vehicle purchase/sales flow (Vehicle.Purchase_Price, General/VAT group + Product group wiring)
      - Purchase Order -> Invoice conversion (Purchase_Header.Order_No)

    Safe to re-run: every step is guarded, so running this script twice (or against a DB
    that already has some of these objects) is a no-op for the parts that already exist.

    Assumption: all new decimal columns use DECIMAL(18,2), matching EF Core's conventional
    default for `decimal`/`decimal?` properties with no explicit precision configured (same as
    the pre-existing Amount/Direct_Unit_Cost/etc. columns on Purchase_Line). Adjust the
    precision below first if your existing BC-mirrored columns use something else.

    Note: General_group.Code and VAT_group.Code are NVARCHAR(10). Any column that FKs to them
    (General_Group_Code / VAT_Group_Code on Purchase_Header, Sales_Invoice_Header,
    Posted_Purchase_Invoice_Header, Posted_Sales_Invoice_Header) must also be NVARCHAR(10) -
    SQL Server rejects FKs between columns of different length/scale. If these columns were
    already created wider (e.g. NVARCHAR(20)) by an earlier ad-hoc run, section 2a narrows them
    first (safe: existing General/VAT group codes are all <= 9 chars today).

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- 1. New lookup tables referenced by later ALTERs (Vendor_posting_group, Labor)
-- ============================================================================

IF OBJECT_ID(N'dbo.Vendor_posting_group', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Vendor_posting_group
    (
        Code             NVARCHAR(20) NOT NULL PRIMARY KEY,
        Description      NVARCHAR(50) NULL,
        Payables_Account NVARCHAR(20) NULL,
        CONSTRAINT FK_VendorPostingGroup_PayablesAccount
            FOREIGN KEY (Payables_Account) REFERENCES dbo.Chart_of_Accounts (Account_No)
    );
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_VendorPostingGroup_PayablesAccount')
BEGIN
    ALTER TABLE dbo.Vendor_posting_group
        ADD CONSTRAINT FK_VendorPostingGroup_PayablesAccount
        FOREIGN KEY (Payables_Account) REFERENCES dbo.Chart_of_Accounts (Account_No);
END;

IF OBJECT_ID(N'dbo.Labor', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Labor
    (
        Code           NVARCHAR(20) NOT NULL PRIMARY KEY,
        Description    NVARCHAR(50) NULL,
        VAT_Group_Code NVARCHAR(10) NULL,
        CONSTRAINT FK_Labor_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code)
    );
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Labor_VatGroup')
BEGIN
    ALTER TABLE dbo.Labor
        ADD CONSTRAINT FK_Labor_VatGroup
        FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code);
END;

-- ============================================================================
-- 2. New columns on existing tables
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Chart_of_Accounts') AND name = 'VAT_Group_Code')
BEGIN
    ALTER TABLE dbo.Chart_of_Accounts ADD VAT_Group_Code NVARCHAR(10) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ChartOfAccounts_VatGroup')
BEGIN
    ALTER TABLE dbo.Chart_of_Accounts
        ADD CONSTRAINT FK_ChartOfAccounts_VatGroup
        FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code);
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.General_Posting_Setup') AND name = 'Rounding_Account')
BEGIN
    ALTER TABLE dbo.General_Posting_Setup ADD Rounding_Account NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_GeneralPostingSetup_RoundingAccount')
BEGIN
    ALTER TABLE dbo.General_Posting_Setup
        ADD CONSTRAINT FK_GeneralPostingSetup_RoundingAccount
        FOREIGN KEY (Rounding_Account) REFERENCES dbo.Chart_of_Accounts (Account_No);
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Item') AND name = 'Unit_Cost')
BEGIN
    ALTER TABLE dbo.Item ADD Unit_Cost DECIMAL(18, 2) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'Order_No')
BEGIN
    ALTER TABLE dbo.Purchase_Header ADD Order_No NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'General_Group_Code')
BEGIN
    ALTER TABLE dbo.Purchase_Header ADD General_Group_Code NVARCHAR(10) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'VAT_Group_Code')
BEGIN
    ALTER TABLE dbo.Purchase_Header ADD VAT_Group_Code NVARCHAR(10) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Line') AND name = 'Product_Group_Code')
BEGIN
    ALTER TABLE dbo.Purchase_Line ADD Product_Group_Code NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PurchaseLine_ProductGroup')
BEGIN
    ALTER TABLE dbo.Purchase_Line
        ADD CONSTRAINT FK_PurchaseLine_ProductGroup
        FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code);
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Vehicle') AND name = 'Purchase_Price')
BEGIN
    ALTER TABLE dbo.Vehicle ADD Purchase_Price DECIMAL(18, 2) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Vendor') AND name = 'VendorPostingGroup')
BEGIN
    ALTER TABLE dbo.Vendor ADD VendorPostingGroup NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Vendor_VendorPostingGroup')
BEGIN
    ALTER TABLE dbo.Vendor
        ADD CONSTRAINT FK_Vendor_VendorPostingGroup
        FOREIGN KEY (VendorPostingGroup) REFERENCES dbo.Vendor_posting_group (Code);
END;

-- ============================================================================
-- 2a. Narrow General_Group_Code/VAT_Group_Code to NVARCHAR(10) wherever an earlier
--     ad-hoc run (or a future CREATE TABLE further below) left them wider than the
--     General_group(Code)/VAT_group(Code) columns they need to FK to.
-- ============================================================================

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'General_Group_Code' AND max_length > 20)
BEGIN
    ALTER TABLE dbo.Purchase_Header ALTER COLUMN General_Group_Code NVARCHAR(10) NULL;
END;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'VAT_Group_Code' AND max_length > 20)
BEGIN
    ALTER TABLE dbo.Purchase_Header ALTER COLUMN VAT_Group_Code NVARCHAR(10) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PurchaseHeader_GeneralGroup')
BEGIN
    ALTER TABLE dbo.Purchase_Header
        ADD CONSTRAINT FK_PurchaseHeader_GeneralGroup
        FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code);
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PurchaseHeader_VatGroup')
BEGIN
    ALTER TABLE dbo.Purchase_Header
        ADD CONSTRAINT FK_PurchaseHeader_VatGroup
        FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code);
END;

-- ============================================================================
-- 3. GL_Entry
-- ============================================================================

IF OBJECT_ID(N'dbo.GL_Entry', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.GL_Entry
    (
        Entry_No      INT IDENTITY (1, 1) NOT NULL PRIMARY KEY,
        Posting_Date  DATE NOT NULL,
        Document_No   NVARCHAR(20) NOT NULL,
        Document_Type NVARCHAR(20) NULL,
        Account_No    NVARCHAR(20) NOT NULL,
        Debit_Amount  DECIMAL(18, 2) NOT NULL,
        Credit_Amount DECIMAL(18, 2) NOT NULL,
        Description   NVARCHAR(100) NULL,
        CONSTRAINT FK_GLEntry_Account
            FOREIGN KEY (Account_No) REFERENCES dbo.Chart_of_Accounts (Account_No)
    );
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_GLEntry_Account')
BEGIN
    ALTER TABLE dbo.GL_Entry
        ADD CONSTRAINT FK_GLEntry_Account
        FOREIGN KEY (Account_No) REFERENCES dbo.Chart_of_Accounts (Account_No);
END;

-- ============================================================================
-- 4. Sales Invoice (draft) header/line
-- ============================================================================

IF OBJECT_ID(N'dbo.Sales_Invoice_Header', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sales_Invoice_Header
    (
        Document_No          NVARCHAR(20) NOT NULL PRIMARY KEY,
        Posting_Date         DATE NULL,
        Customer_No          NVARCHAR(20) NULL,
        General_Group_Code   NVARCHAR(10) NULL,
        VAT_Group_Code       NVARCHAR(10) NULL,
        Currency_Code        NVARCHAR(10) NULL,
        Amount               DECIMAL(18, 2) NULL,
        Amount_Including_VAT DECIMAL(18, 2) NULL,
        Status               NVARCHAR(20) NOT NULL DEFAULT 'Draft',
        CONSTRAINT FK_SalesInvoiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code),
        CONSTRAINT FK_SalesInvoiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code)
    );
END;
ELSE
BEGIN
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'General_Group_Code' AND max_length > 20)
        ALTER TABLE dbo.Sales_Invoice_Header ALTER COLUMN General_Group_Code NVARCHAR(10) NULL;

    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'VAT_Group_Code' AND max_length > 20)
        ALTER TABLE dbo.Sales_Invoice_Header ALTER COLUMN VAT_Group_Code NVARCHAR(10) NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalesInvoiceHeader_GeneralGroup')
        ALTER TABLE dbo.Sales_Invoice_Header
            ADD CONSTRAINT FK_SalesInvoiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalesInvoiceHeader_VatGroup')
        ALTER TABLE dbo.Sales_Invoice_Header
            ADD CONSTRAINT FK_SalesInvoiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code);
END;

IF OBJECT_ID(N'dbo.Sales_Invoice_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sales_Invoice_Line
    (
        Document_No        NVARCHAR(20) NOT NULL,
        Line_No             INT NOT NULL,
        Type                NVARCHAR(20) NULL,
        No_                 NVARCHAR(20) NULL,
        Description         NVARCHAR(100) NULL,
        Quantity            DECIMAL(18, 2) NULL,
        Unit_Price          DECIMAL(18, 2) NULL,
        Product_Group_Code  NVARCHAR(20) NULL,
        Line_Amount         DECIMAL(18, 2) NULL,
        VAT_Percent         DECIMAL(18, 2) NULL,
        CONSTRAINT PK_Sales_Invoice_Line PRIMARY KEY (Document_No, Line_No),
        CONSTRAINT FK_SalesInvoiceLine_Header
            FOREIGN KEY (Document_No) REFERENCES dbo.Sales_Invoice_Header (Document_No),
        CONSTRAINT FK_SalesInvoiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code)
    );
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalesInvoiceLine_Header')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line
        ADD CONSTRAINT FK_SalesInvoiceLine_Header
        FOREIGN KEY (Document_No) REFERENCES dbo.Sales_Invoice_Header (Document_No);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_SalesInvoiceLine_ProductGroup')
        ALTER TABLE dbo.Sales_Invoice_Line
            ADD CONSTRAINT FK_SalesInvoiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code);
END;

-- ============================================================================
-- 5. Posted Sales Invoice header/line
-- ============================================================================

IF OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Posted_Sales_Invoice_Header
    (
        Document_No          NVARCHAR(20) NOT NULL PRIMARY KEY,
        Posting_Date         DATE NULL,
        Customer_No          NVARCHAR(20) NULL,
        General_Group_Code   NVARCHAR(10) NULL,
        VAT_Group_Code       NVARCHAR(10) NULL,
        Currency_Code        NVARCHAR(10) NULL,
        Amount               DECIMAL(18, 2) NULL,
        Amount_Including_VAT DECIMAL(18, 2) NULL,
        Posted_At            DATETIME2 NOT NULL,
        Posted_By            NVARCHAR(50) NULL,
        CONSTRAINT FK_PostedSalesInvoiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code),
        CONSTRAINT FK_PostedSalesInvoiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code)
    );
END;
ELSE
BEGIN
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'General_Group_Code' AND max_length > 20)
        ALTER TABLE dbo.Posted_Sales_Invoice_Header ALTER COLUMN General_Group_Code NVARCHAR(10) NULL;

    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'VAT_Group_Code' AND max_length > 20)
        ALTER TABLE dbo.Posted_Sales_Invoice_Header ALTER COLUMN VAT_Group_Code NVARCHAR(10) NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedSalesInvoiceHeader_GeneralGroup')
        ALTER TABLE dbo.Posted_Sales_Invoice_Header
            ADD CONSTRAINT FK_PostedSalesInvoiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedSalesInvoiceHeader_VatGroup')
        ALTER TABLE dbo.Posted_Sales_Invoice_Header
            ADD CONSTRAINT FK_PostedSalesInvoiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code);
END;

IF OBJECT_ID(N'dbo.Posted_Sales_Invoice_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Posted_Sales_Invoice_Line
    (
        Document_No        NVARCHAR(20) NOT NULL,
        Line_No             INT NOT NULL,
        Type                NVARCHAR(20) NULL,
        No_                 NVARCHAR(20) NULL,
        Description         NVARCHAR(100) NULL,
        Quantity            DECIMAL(18, 2) NULL,
        Unit_Price          DECIMAL(18, 2) NULL,
        Product_Group_Code  NVARCHAR(20) NULL,
        Line_Amount         DECIMAL(18, 2) NULL,
        VAT_Percent         DECIMAL(18, 2) NULL,
        CONSTRAINT PK_Posted_Sales_Invoice_Line PRIMARY KEY (Document_No, Line_No),
        CONSTRAINT FK_PostedSalesInvoiceLine_Header
            FOREIGN KEY (Document_No) REFERENCES dbo.Posted_Sales_Invoice_Header (Document_No),
        CONSTRAINT FK_PostedSalesInvoiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code)
    );
END
ELSE IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedSalesInvoiceLine_Header')
BEGIN
    ALTER TABLE dbo.Posted_Sales_Invoice_Line
        ADD CONSTRAINT FK_PostedSalesInvoiceLine_Header
        FOREIGN KEY (Document_No) REFERENCES dbo.Posted_Sales_Invoice_Header (Document_No);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedSalesInvoiceLine_ProductGroup')
        ALTER TABLE dbo.Posted_Sales_Invoice_Line
            ADD CONSTRAINT FK_PostedSalesInvoiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code);
END;

-- ============================================================================
-- 6. Posted Purchase Invoice header/line
-- ============================================================================

IF OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Header', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Posted_Purchase_Invoice_Header
    (
        Document_No          NVARCHAR(20) NOT NULL PRIMARY KEY,
        Buy_from_Vendor_No   NVARCHAR(20) NULL,
        Pay_to_Vendor_No     NVARCHAR(20) NULL,
        Posting_Date         DATE NULL,
        Document_Date        DATE NULL,
        Due_Date             DATE NULL,
        Vendor_Invoice_No    NVARCHAR(20) NULL,
        Currency_Code        NVARCHAR(10) NULL,
        General_Group_Code   NVARCHAR(10) NULL,
        VAT_Group_Code       NVARCHAR(10) NULL,
        Amount               DECIMAL(18, 2) NULL,
        Amount_Including_VAT DECIMAL(18, 2) NULL,
        Posted_At            DATETIME2 NOT NULL,
        Posted_By            NVARCHAR(50) NULL,
        CONSTRAINT FK_PostedPurchaseInvoiceHeader_BuyFromVendor
            FOREIGN KEY (Buy_from_Vendor_No) REFERENCES dbo.Vendor (No_),
        CONSTRAINT FK_PostedPurchaseInvoiceHeader_PayToVendor
            FOREIGN KEY (Pay_to_Vendor_No) REFERENCES dbo.Vendor (No_),
        CONSTRAINT FK_PostedPurchaseInvoiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code),
        CONSTRAINT FK_PostedPurchaseInvoiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code)
    );
END;
ELSE
BEGIN
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Header') AND name = 'General_Group_Code' AND max_length > 20)
        ALTER TABLE dbo.Posted_Purchase_Invoice_Header ALTER COLUMN General_Group_Code NVARCHAR(10) NULL;

    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Header') AND name = 'VAT_Group_Code' AND max_length > 20)
        ALTER TABLE dbo.Posted_Purchase_Invoice_Header ALTER COLUMN VAT_Group_Code NVARCHAR(10) NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedPurchaseInvoiceHeader_BuyFromVendor')
        ALTER TABLE dbo.Posted_Purchase_Invoice_Header
            ADD CONSTRAINT FK_PostedPurchaseInvoiceHeader_BuyFromVendor
            FOREIGN KEY (Buy_from_Vendor_No) REFERENCES dbo.Vendor (No_);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedPurchaseInvoiceHeader_PayToVendor')
        ALTER TABLE dbo.Posted_Purchase_Invoice_Header
            ADD CONSTRAINT FK_PostedPurchaseInvoiceHeader_PayToVendor
            FOREIGN KEY (Pay_to_Vendor_No) REFERENCES dbo.Vendor (No_);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedPurchaseInvoiceHeader_GeneralGroup')
        ALTER TABLE dbo.Posted_Purchase_Invoice_Header
            ADD CONSTRAINT FK_PostedPurchaseInvoiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedPurchaseInvoiceHeader_VatGroup')
        ALTER TABLE dbo.Posted_Purchase_Invoice_Header
            ADD CONSTRAINT FK_PostedPurchaseInvoiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code);
END;

IF OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Posted_Purchase_Invoice_Line
    (
        Document_No           NVARCHAR(20) NOT NULL,
        Line_No                INT NOT NULL,
        Type                   NVARCHAR(20) NULL,
        No_                    NVARCHAR(20) NULL,
        Description            NVARCHAR(100) NULL,
        Quantity               DECIMAL(18, 2) NULL,
        Direct_Unit_Cost       DECIMAL(18, 2) NULL,
        Product_Group_Code     NVARCHAR(20) NULL,
        VAT_Prod_Posting_Group NVARCHAR(10) NULL,
        Amount                 DECIMAL(18, 2) NULL,
        Amount_Including_VAT   DECIMAL(18, 2) NULL,
        VAT_Percent            DECIMAL(18, 2) NULL,
        CONSTRAINT PK_Posted_Purchase_Invoice_Line PRIMARY KEY (Document_No, Line_No),
        CONSTRAINT FK_PostedPurchaseInvoiceLine_Header
            FOREIGN KEY (Document_No) REFERENCES dbo.Posted_Purchase_Invoice_Header (Document_No),
        CONSTRAINT FK_PostedPurchaseInvoiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code),
        CONSTRAINT FK_PostedPurchaseInvoiceLine_VatProdPostingGroup
            FOREIGN KEY (VAT_Prod_Posting_Group) REFERENCES dbo.[VAT_group] (Code)
    );
END
ELSE
BEGIN
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Line') AND name = 'VAT_Prod_Posting_Group' AND max_length > 20)
        ALTER TABLE dbo.Posted_Purchase_Invoice_Line ALTER COLUMN VAT_Prod_Posting_Group NVARCHAR(10) NULL;

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedPurchaseInvoiceLine_Header')
        ALTER TABLE dbo.Posted_Purchase_Invoice_Line
            ADD CONSTRAINT FK_PostedPurchaseInvoiceLine_Header
            FOREIGN KEY (Document_No) REFERENCES dbo.Posted_Purchase_Invoice_Header (Document_No);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedPurchaseInvoiceLine_ProductGroup')
        ALTER TABLE dbo.Posted_Purchase_Invoice_Line
            ADD CONSTRAINT FK_PostedPurchaseInvoiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code);

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_PostedPurchaseInvoiceLine_VatProdPostingGroup')
        ALTER TABLE dbo.Posted_Purchase_Invoice_Line
            ADD CONSTRAINT FK_PostedPurchaseInvoiceLine_VatProdPostingGroup
            FOREIGN KEY (VAT_Prod_Posting_Group) REFERENCES dbo.[VAT_group] (Code);
END;

COMMIT TRANSACTION;
