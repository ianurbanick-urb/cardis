USE [CARDIS_test];
GO

/*
    013_AddPurchaseReceipt.sql

    Splits the physical receipt of goods from the vendor's invoice:
    Purchase Order -> Purchase Receipt -> Purchase Invoice. Stock (Item_Ledger_Entry) is
    now written when the goods arrive, not when they are invoiced.

    New tables
      - Purchase_Receipt_Header / Purchase_Receipt_Line: the posted, non-editable receipt
        archive. Purchase_Receipt_Line.Quantity_Invoiced tracks how much of each received
        line the vendor has already billed, so a receipt can be invoiced in parts.

    New columns
      - Purchase_Header.Expected_Receipt_Date, Purchase_Line.Expected_Receipt_Date: when the
        goods are due; the line's copy is seeded from the header when the line is created.
      - Item_Ledger_Entry.Document_Line_No + Receipt_No: which receipt line created the
        inbound layer, so the invoice can find that exact layer later (it corrects the layer's
        cost when the vendor bills a different price).
      - Posted_Purchase_Invoice_Line.Receipt_No + Receipt_Line_No: which receipt line the
        invoiced line came from.

    Purchase_Line already carries the BC tracking fields (Qty_to_Receive, Quantity_Received,
    Qty_to_Invoice, Quantity_Invoiced, Qty_Rcd_Not_Invoiced, Amt_Rcd_Not_Invoiced, Receipt_No,
    Receipt_Line_No, Order_Line_No, Purch_Order_No), so this script adds none of them - only
    Expected_Receipt_Date was missing.

    No. Series: register PURCH_RECEIPT, wired to a new series PR-PRAHA-001 the same way
    SI-PRAHA-001 / PI-PRAHA-001 are wired for the branch's invoices.

    Only CREATE / ALTER / guarded INSERT - nothing is dropped or deleted. Safe to re-run.

    Running it elsewhere: change the USE above to the target database.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- 1. Purchase_Receipt_Header - the posted receipt (never edited afterwards)
-- ============================================================================

IF OBJECT_ID(N'dbo.Purchase_Receipt_Header', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Purchase_Receipt_Header
    (
        Receipt_No          NVARCHAR(20) NOT NULL PRIMARY KEY,
        Posting_Date        DATE NULL,
        Buy_from_Vendor_No  NVARCHAR(20) NULL,
        Order_No            NVARCHAR(20) NULL,
        Vendor_Shipment_No  NVARCHAR(35) NULL,
        Location_Code       NVARCHAR(20) NULL,
        Posted_At           DATETIME2 NOT NULL CONSTRAINT DF_PurchaseReceiptHeader_PostedAt DEFAULT (GETDATE()),
        Posted_By           NVARCHAR(50) NULL,
        CONSTRAINT FK_PurchaseReceiptHeader_Location
            FOREIGN KEY (Location_Code) REFERENCES dbo.Location (Code)
    );
END;

-- ============================================================================
-- 2. Purchase_Receipt_Line
-- ============================================================================

IF OBJECT_ID(N'dbo.Purchase_Receipt_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Purchase_Receipt_Line
    (
        Receipt_No        NVARCHAR(20) NOT NULL,
        Line_No           INT NOT NULL,
        Order_No          NVARCHAR(20) NULL,
        Order_Line_No     INT NULL,
        Type              NVARCHAR(20) NULL,
        No_               NVARCHAR(20) NULL,
        Description       NVARCHAR(100) NULL,
        Unit_of_Measure   NVARCHAR(10) NULL,
        Quantity          DECIMAL(18, 2) NULL,
        Direct_Unit_Cost  DECIMAL(18, 2) NULL,
        Location_Code     NVARCHAR(20) NULL,
        Quantity_Invoiced DECIMAL(18, 2) NOT NULL CONSTRAINT DF_PurchaseReceiptLine_QuantityInvoiced DEFAULT (0),
        CONSTRAINT PK_Purchase_Receipt_Line PRIMARY KEY (Receipt_No, Line_No),
        CONSTRAINT FK_PurchaseReceiptLine_Header
            FOREIGN KEY (Receipt_No) REFERENCES dbo.Purchase_Receipt_Header (Receipt_No),
        CONSTRAINT FK_PurchaseReceiptLine_Location
            FOREIGN KEY (Location_Code) REFERENCES dbo.Location (Code)
    );
END;

-- ============================================================================
-- 3. Expected receipt date on the order and its lines
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'Expected_Receipt_Date')
BEGIN
    ALTER TABLE dbo.Purchase_Header ADD Expected_Receipt_Date DATE NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Line') AND name = 'Expected_Receipt_Date')
BEGIN
    ALTER TABLE dbo.Purchase_Line ADD Expected_Receipt_Date DATE NULL;
END;

-- ============================================================================
-- 4. Item ledger: which receipt line produced the inbound layer
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Item_Ledger_Entry') AND name = 'Document_Line_No')
BEGIN
    ALTER TABLE dbo.Item_Ledger_Entry ADD Document_Line_No INT NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Item_Ledger_Entry') AND name = 'Receipt_No')
BEGIN
    ALTER TABLE dbo.Item_Ledger_Entry ADD Receipt_No NVARCHAR(20) NULL;
END;

-- ============================================================================
-- 5. Posted invoice line: back-reference to the receipt line
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Line') AND name = 'Receipt_No')
BEGIN
    ALTER TABLE dbo.Posted_Purchase_Invoice_Line ADD Receipt_No NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Line') AND name = 'Receipt_Line_No')
BEGIN
    ALTER TABLE dbo.Posted_Purchase_Invoice_Line ADD Receipt_Line_No INT NULL;
END;

COMMIT TRANSACTION;
GO

-- ============================================================================
-- 6. No. Series for the receipt, per branch, like the invoice series
--    (separate batch: the FKs/columns above must exist first)
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM dbo.Number_Series WHERE Code = 'PR-PRAHA-001')
BEGIN
    INSERT INTO dbo.Number_Series (Code, Description, DefaultNos, ManualNos)
    VALUES ('PR-PRAHA-001', 'Purchase Receipt - Praha', 1, 0);
END;

IF NOT EXISTS (SELECT 1 FROM dbo.NumberSeriesLine WHERE SeriesCode = 'PR-PRAHA-001')
BEGIN
    INSERT INTO dbo.NumberSeriesLine (SeriesCode, StartingNo, IncrementByNo)
    VALUES ('PR-PRAHA-001', 'PR-PRAHA-001', 1);
END;

IF NOT EXISTS (SELECT 1 FROM dbo.NoSeriesSetup WHERE RegisterCode = 'PURCH_RECEIPT')
BEGIN
    INSERT INTO dbo.NoSeriesSetup (RegisterCode, NoSeriesCode)
    VALUES ('PURCH_RECEIPT', 'PR-PRAHA-001');
END;
GO
