USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    021_AddDocumentDefaults.sql

    A document copies what it needs from the customer, the vendor and the item at the
    moment they are picked, instead of reading it back from the card later. A customer
    who moves to another posting group next year must not change what last year's invoice
    posted, so the columns below are the document's own snapshot.

    New columns
      Sales_Invoice_Header
        - Customer_Posting_Group : which receivables account the invoice posts to. Posting
                                   reads it here first and falls back to the customer's own
                                   group, so documents written before this migration post
                                   exactly as they did.
        - Salesperson_Code       : from the customer, else from the user who wrote it.
        - Sell_to_Address_ID     : the address as it stood when the document was written.
        - Bill_to_Customer_No / _Name / Bill_to_Address_ID : who is invoiced. Seeded equal
                                   to sell-to, which is the ordinary case.
      Posted_Sales_Invoice_Header : the same snapshot, carried over by posting.
      Purchase_Header / Posted_Purchase_Invoice_Header
        - Vendor_Posting_Group   : the payables counterpart, same fallback rule.
      Sales_Invoice_Line
        - VAT_Prod_Posting_Group : the item's VAT group as picked. Only the percent was
                                   stored before, so a line could not say which setup row
                                   produced it. Purchase_Line already had the column.
        - Description_2          : the item's second description line, as on purchase.
      Posted_Sales_Invoice_Line
        - VAT_Prod_Posting_Group
      Payment_term
        - Due_Date_Days          : how many days after the document date the invoice falls
                                   due, which is what makes Due_Date computable at all.

    The payment terms themselves are seeded here: the table was empty, so there was
    nothing for a document to inherit.

    Only ALTER / guarded INSERT - nothing is dropped and it can be run again.
    Run with sqlcmd -f 65001: Czech captions, saved as UTF-8.
*/

SET XACT_ABORT ON;

-- ============================================================================
-- 1. Payment terms carry a day count
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Payment_term') AND name = 'Due_Date_Days')
BEGIN
    ALTER TABLE dbo.Payment_term ADD Due_Date_Days INT NULL;
END;
GO

MERGE dbo.Payment_term AS target
USING (VALUES
    ('HOTOVE', N'Hotově při převzetí',  0),
    ('7DNI',   N'Splatnost 7 dnů',      7),
    ('14DNI',  N'Splatnost 14 dnů',    14),
    ('30DNI',  N'Splatnost 30 dnů',    30),
    ('60DNI',  N'Splatnost 60 dnů',    60)
) AS source (Code, Description, Due_Date_Days)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Description = source.Description, Due_Date_Days = source.Due_Date_Days
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description, Due_Date_Days)
    VALUES (source.Code, source.Description, source.Due_Date_Days);
GO

-- ============================================================================
-- 2. Sales header: the customer's snapshot
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Customer_Posting_Group')
    ALTER TABLE dbo.Sales_Invoice_Header ADD Customer_Posting_Group NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Salesperson_Code')
    ALTER TABLE dbo.Sales_Invoice_Header ADD Salesperson_Code NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Sell_to_Address_ID')
    ALTER TABLE dbo.Sales_Invoice_Header ADD Sell_to_Address_ID INT NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Bill_to_Customer_No')
    ALTER TABLE dbo.Sales_Invoice_Header ADD Bill_to_Customer_No NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Bill_to_Customer_Name')
    ALTER TABLE dbo.Sales_Invoice_Header ADD Bill_to_Customer_Name NVARCHAR(100) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Header') AND name = 'Bill_to_Address_ID')
    ALTER TABLE dbo.Sales_Invoice_Header ADD Bill_to_Address_ID INT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Customer_Posting_Group')
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Customer_Posting_Group NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Salesperson_Code')
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Salesperson_Code NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Bill_to_Customer_No')
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Bill_to_Customer_No NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Header') AND name = 'Bill_to_Customer_Name')
    ALTER TABLE dbo.Posted_Sales_Invoice_Header ADD Bill_to_Customer_Name NVARCHAR(100) NULL;
GO

-- ============================================================================
-- 3. Purchase header: the vendor's snapshot
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Purchase_Header') AND name = 'Vendor_Posting_Group')
    ALTER TABLE dbo.Purchase_Header ADD Vendor_Posting_Group NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Purchase_Invoice_Header') AND name = 'Vendor_Posting_Group')
    ALTER TABLE dbo.Posted_Purchase_Invoice_Header ADD Vendor_Posting_Group NVARCHAR(20) NULL;
GO

-- ============================================================================
-- 4. Sales lines catch up with purchase lines
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'VAT_Prod_Posting_Group')
    ALTER TABLE dbo.Sales_Invoice_Line ADD VAT_Prod_Posting_Group NVARCHAR(20) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Description_2')
    ALTER TABLE dbo.Sales_Invoice_Line ADD Description_2 NVARCHAR(100) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Posted_Sales_Invoice_Line') AND name = 'VAT_Prod_Posting_Group')
    ALTER TABLE dbo.Posted_Sales_Invoice_Line ADD VAT_Prod_Posting_Group NVARCHAR(20) NULL;
GO

-- ============================================================================
-- 5. Bill-to on documents that already exist equals sell-to, which is what they meant
-- ============================================================================

UPDATE dbo.Sales_Invoice_Header
SET Bill_to_Customer_No = Customer_No,
    Bill_to_Customer_Name = Sell_to_Customer_Name
WHERE Bill_to_Customer_No IS NULL
  AND Customer_No IS NOT NULL;
GO

SELECT Code, Description, Due_Date_Days FROM dbo.Payment_term ORDER BY Due_Date_Days;
GO
