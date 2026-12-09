USE [CARDIS_test];
GO

/*
    018_AddSalesShipment.sql

    Splits the physical shipment of goods from the customer's invoice:
    Sales Order -> Sales Shipment -> Sales Invoice. Stock (Item_Ledger_Entry) now leaves
    when the goods go out, not when they are invoiced - the mirror image of what 013 did
    for the purchase side.

    New tables
      - Sales_Shipment_Header / Sales_Shipment_Line: the posted, non-editable shipment
        archive. Sales_Shipment_Line.Cost_Amount holds the FIFO cost the shipment consumed
        (positive), which is what the invoice turns into COGS; Quantity_Invoiced tracks how
        much of each shipped line has already been billed, so a shipment can be invoiced in
        parts.

    New columns
      - Sales_Invoice_Line: the BC tracking fields the purchase side already had
        (Qty_to_Ship, Quantity_Shipped, Qty_to_Invoice, Quantity_Invoiced,
        Qty_Shipped_Not_Invoiced) plus the back-references Shipment_No, Shipment_Line_No,
        Order_No, Order_Line_No. One table carries orders and invoices alike, so the
        tracking fields live on the order rows and the back-references on the invoice rows.
      - Posted_Sales_Invoice_Line: Shipment_No, Shipment_Line_No, Order_No, Order_Line_No -
        which shipment line the invoiced line came from.

    Rights
      - Sales.Shipment.Post is new: shipping is its own action, not a side effect of being
        allowed to invoice. Granted to PARTS_SALES, WAREHOUSE and ADMIN.

    No. Series: register SALES_SHIPMENT, one series per branch and location that already
    has a Sales Invoice series, numbered SH-<location>-000.

    Menu and home page: "Výdej zboží" under Sklad, and the "Vydáno" widget under Prodej.

    Only CREATE / ALTER / guarded INSERT - nothing is dropped or deleted. Safe to re-run.

    Running it elsewhere: change the USE above to the target database.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- 1. Sales_Shipment_Header - the posted shipment (never edited afterwards)
-- ============================================================================

IF OBJECT_ID(N'dbo.Sales_Shipment_Header', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sales_Shipment_Header
    (
        Shipment_No          NVARCHAR(20) NOT NULL PRIMARY KEY,
        Posting_Date         DATE NULL,
        Sell_to_Customer_No  NVARCHAR(20) NULL,
        Order_No             NVARCHAR(20) NULL,
        Branch_ID            NVARCHAR(10) NULL,
        Location_Code        NVARCHAR(20) NULL,
        Posted_At            DATETIME2 NOT NULL CONSTRAINT DF_SalesShipmentHeader_PostedAt DEFAULT (GETDATE()),
        Posted_By            NVARCHAR(50) NULL,
        CONSTRAINT FK_SalesShipmentHeader_Location
            FOREIGN KEY (Location_Code) REFERENCES dbo.Location (Code)
    );
END;

-- ============================================================================
-- 2. Sales_Shipment_Line
-- ============================================================================

IF OBJECT_ID(N'dbo.Sales_Shipment_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sales_Shipment_Line
    (
        Shipment_No       NVARCHAR(20) NOT NULL,
        Line_No           INT NOT NULL,
        Order_No          NVARCHAR(20) NULL,
        Order_Line_No     INT NULL,
        Type              NVARCHAR(20) NULL,
        No_               NVARCHAR(20) NULL,
        Description       NVARCHAR(100) NULL,
        Unit_of_Measure   NVARCHAR(10) NULL,
        Quantity          DECIMAL(18, 2) NULL,
        Location_Code     NVARCHAR(20) NULL,
        -- The FIFO cost this line took out of stock, positive. The invoice turns it into
        -- COGS pro rata, so it is never recomputed from the ledger afterwards.
        Cost_Amount       DECIMAL(18, 2) NOT NULL CONSTRAINT DF_SalesShipmentLine_CostAmount DEFAULT (0),
        Quantity_Invoiced DECIMAL(18, 2) NOT NULL CONSTRAINT DF_SalesShipmentLine_QuantityInvoiced DEFAULT (0),
        CONSTRAINT PK_Sales_Shipment_Line PRIMARY KEY (Shipment_No, Line_No),
        CONSTRAINT FK_SalesShipmentLine_Header
            FOREIGN KEY (Shipment_No) REFERENCES dbo.Sales_Shipment_Header (Shipment_No),
        CONSTRAINT FK_SalesShipmentLine_Location
            FOREIGN KEY (Location_Code) REFERENCES dbo.Location (Code)
    );
END;

-- ============================================================================
-- 3. Tracking and back-reference columns on the sales line
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Qty_to_Ship')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Qty_to_Ship DECIMAL(18, 2) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Quantity_Shipped')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Quantity_Shipped DECIMAL(18, 2) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Qty_to_Invoice')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Qty_to_Invoice DECIMAL(18, 2) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Quantity_Invoiced')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Quantity_Invoiced DECIMAL(18, 2) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Qty_Shipped_Not_Invoiced')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Qty_Shipped_Not_Invoiced DECIMAL(18, 2) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Shipment_No')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Shipment_No NVARCHAR(20) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Shipment_Line_No')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Shipment_Line_No INT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Order_No')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Order_No NVARCHAR(20) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Order_Line_No')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Order_Line_No INT NULL;

-- ============================================================================
-- 4. The same back-references on the posted invoice line
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Line') AND name = 'Shipment_No')
    ALTER TABLE dbo.Posted_Sales_Invoice_Line ADD Shipment_No NVARCHAR(20) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Line') AND name = 'Shipment_Line_No')
    ALTER TABLE dbo.Posted_Sales_Invoice_Line ADD Shipment_Line_No INT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Line') AND name = 'Order_No')
    ALTER TABLE dbo.Posted_Sales_Invoice_Line ADD Order_No NVARCHAR(20) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Line') AND name = 'Order_Line_No')
    ALTER TABLE dbo.Posted_Sales_Invoice_Line ADD Order_Line_No INT NULL;

COMMIT TRANSACTION;
GO

-- ============================================================================
-- 5. Existing open orders start from a known state
--    (separate batch: the columns above have to exist first)
-- ============================================================================

UPDATE dbo.Sales_Invoice_Line
SET Quantity_Shipped        = ISNULL(Quantity_Shipped, 0),
    Quantity_Invoiced       = ISNULL(Quantity_Invoiced, 0),
    Qty_Shipped_Not_Invoiced = ISNULL(Qty_Shipped_Not_Invoiced, 0),
    Qty_to_Ship             = ISNULL(Qty_to_Ship, ISNULL(Quantity, 0) - ISNULL(Quantity_Shipped, 0)),
    Qty_to_Invoice          = ISNULL(Qty_to_Invoice, 0)
WHERE Document_Type = 'Order';
GO

-- ============================================================================
-- 6. The right to ship
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM dbo.Permission WHERE Code = 'Sales.Shipment.Post')
BEGIN
    INSERT INTO dbo.Permission (Code, Area, Description, Sort_Order)
    VALUES ('Sales.Shipment.Post', N'Sales', N'Výdej zboží - vydat', 235);
END;

INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT r.Role_Code, 'Sales.Shipment.Post'
FROM (VALUES ('PARTS_SALES'), ('WAREHOUSE'), ('ADMIN')) AS r (Role_Code)
WHERE EXISTS (SELECT 1 FROM dbo.Role WHERE Code = r.Role_Code)
  AND NOT EXISTS (
      SELECT 1 FROM dbo.Role_Permission existing
      WHERE existing.Role_Code = r.Role_Code
        AND existing.Permission_Code = 'Sales.Shipment.Post');
GO

-- ============================================================================
-- 7. No. Series: one shipment series per branch and location that sells
-- ============================================================================

-- The series themselves, named after the location so a number says where it was made.
INSERT INTO dbo.Number_Series (Code, Description, DefaultNos, ManualNos)
SELECT DISTINCT
    'SH_' + setup.Location_Code,
    N'Výdej zboží - ' + setup.Location_Code,
    1,
    0
FROM dbo.No_Series_Setup setup
WHERE setup.Register_Code = 'SALES_INVOICE'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.Number_Series series
      WHERE series.Code = 'SH_' + setup.Location_Code);

INSERT INTO dbo.NumberSeriesLine (SeriesCode, StartingDate, StartingNo, IncrementByNo)
SELECT DISTINCT
    'SH_' + setup.Location_Code,
    CAST(GETDATE() AS DATE),
    'SH-' + setup.Location_Code + '-000',
    1
FROM dbo.No_Series_Setup setup
WHERE setup.Register_Code = 'SALES_INVOICE'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.NumberSeriesLine line
      WHERE line.SeriesCode = 'SH_' + setup.Location_Code);

-- One assignment per branch/location that already has a Sales Invoice series.
INSERT INTO dbo.No_Series_Setup (Branch_ID, Location_Code, Register_Code, No_Series_Code)
SELECT setup.Branch_ID, setup.Location_Code, 'SALES_SHIPMENT', 'SH_' + setup.Location_Code
FROM dbo.No_Series_Setup setup
WHERE setup.Register_Code = 'SALES_INVOICE'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.No_Series_Setup existing
      WHERE existing.Branch_ID = setup.Branch_ID
        AND existing.Location_Code = setup.Location_Code
        AND existing.Register_Code = 'SALES_SHIPMENT');
GO

-- ============================================================================
-- 8. Menu entry and home-page widget
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM dbo.Menu_Item WHERE Code = 'SALES_SHIPMENT')
BEGIN
    INSERT INTO dbo.Menu_Item (Code, Group_Name, Title, Controller, Action, Route_Values, Icon, Sort_Order, Hidden, Required_Permission)
    VALUES ('SALES_SHIPMENT', N'Sklad', N'Výdej zboží', 'GoodsShipment', 'Index', NULL, 'bi-box-arrow-up', 125, 0, 'Sales.Shipment.Post');
END;

IF NOT EXISTS (SELECT 1 FROM dbo.Menu_Item WHERE Code = 'SALES_SHIPMENTS_ARCHIVE')
BEGIN
    INSERT INTO dbo.Menu_Item (Code, Group_Name, Title, Controller, Action, Route_Values, Icon, Sort_Order, Hidden, Required_Permission)
    VALUES ('SALES_SHIPMENTS_ARCHIVE', N'Sklad', N'Výdeje (archiv)', 'SalesShipments', 'Index', NULL, 'bi-box-arrow-right', 135, 0, 'Sales.Shipment.Post');
END;

IF NOT EXISTS (SELECT 1 FROM dbo.Home_Widget WHERE Code = 'SALES_SHIPPED')
BEGIN
    INSERT INTO dbo.Home_Widget (Code, Title, Category, Sort_Order)
    VALUES ('SALES_SHIPPED', N'Vydáno', N'Prodej', 40);
END;

-- Every role that already watches the sales blocks gets the new one too.
INSERT INTO dbo.Role_Home_Widget (Role_Code, Widget_Code)
SELECT DISTINCT existing.Role_Code, 'SALES_SHIPPED'
FROM dbo.Role_Home_Widget existing
WHERE existing.Widget_Code = 'SALES_READY'
  AND NOT EXISTS (
      SELECT 1 FROM dbo.Role_Home_Widget already
      WHERE already.Role_Code = existing.Role_Code
        AND already.Widget_Code = 'SALES_SHIPPED');
GO

SELECT 'permission' AS What, COUNT(*) AS N FROM dbo.Permission WHERE Code = 'Sales.Shipment.Post'
UNION ALL SELECT 'role_permission', COUNT(*) FROM dbo.Role_Permission WHERE Permission_Code = 'Sales.Shipment.Post'
UNION ALL SELECT 'shipment series', COUNT(*) FROM dbo.No_Series_Setup WHERE Register_Code = 'SALES_SHIPMENT'
UNION ALL SELECT 'menu items', COUNT(*) FROM dbo.Menu_Item WHERE Code IN ('SALES_SHIPMENT', 'SALES_SHIPMENTS_ARCHIVE')
UNION ALL SELECT 'home widget roles', COUNT(*) FROM dbo.Role_Home_Widget WHERE Widget_Code = 'SALES_SHIPPED';
GO
