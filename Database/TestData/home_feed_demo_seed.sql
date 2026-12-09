USE [CARDIS_test];
GO

/*
    home_feed_demo_seed.sql

    Demo data for the parts seller's home page (Home/Index for role PARTS_SALES). It fills
    every block of the feed:

      - TEST-PO-TODAY  nákupní objednávka s termínem dnes      -> "Čeká na příjem"
      - TEST-PO-LATE   nákupní objednávka s termínem včera     -> červený pruh "Po termínu"
      - TEST-SO-COV    prodejní objednávka na ITEM001          -> "K vydání", jakmile je díl skladem
      - TEST-SO-WAIT   prodejní objednávka na díl bez zásoby   -> "Čeká na zboží"
      - TEST-SO-LATE   prodejní objednávka slíbená včera       -> červený pruh "Po termínu"

    Sklad se nefalšuje: "Přijato" a "K vydání" se objeví, až na TEST-PO-TODAY zaúčtuješ příjem
    tlačítkem "Přijmout" (10 ks ITEM001). Dokud se nepřijme, jsou obě prodejní objednávky
    "Čeká na zboží" - což je také správně.

    Pouštěj s UTF-8, jinak se rozsype diakritika:
        sqlcmd -S SQL2019 -E -C -b -f 65001 -i Database\TestData\home_feed_demo_seed.sql

    Skript je idempotentní (IF NOT EXISTS), takže se dá pustit opakovaně.
    Úklid: Database\TestData\home_feed_demo_cleanup.sql
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @today DATE = CAST(GETDATE() AS DATE);
DECLARE @yesterday DATE = DATEADD(DAY, -1, @today);

-- Druhý díl, schválně bez zásoby
IF NOT EXISTS (SELECT 1 FROM dbo.Item WHERE Code = 'TESTPART2')
    INSERT INTO dbo.Item (Code, Description, Product_Group, VAT_Group, Unit_Cost, Item_Type, Base_Unit_of_Measure, Blocked)
    VALUES ('TESTPART2', N'Test díl - brzdové destičky', 'BMW', NULL, 250, 'Inventory', 'KS', 0);

-- Nákupní objednávka s termínem dnes: dva řádky, po jednom na každý díl
IF NOT EXISTS (SELECT 1 FROM dbo.Purchase_Header WHERE Document_Type='Order' AND No_='TEST-PO-TODAY')
    INSERT INTO dbo.Purchase_Header (Document_Type, No_, Buy_from_Vendor_No, Buy_from_Vendor_Name, Posting_Date,
                                     Document_Date, Location_Code, Status, Expected_Receipt_Date)
    VALUES ('Order', 'TEST-PO-TODAY', '10000', N'DOVOZ AUT NA ZAKÁZKU s.r.o.', @today, @today, 'SKLAD1', 'Draft', @today);

IF NOT EXISTS (SELECT 1 FROM dbo.Purchase_Line WHERE Document_Type='Order' AND Document_No='TEST-PO-TODAY' AND Line_No=10000)
    INSERT INTO dbo.Purchase_Line (Document_Type, Document_No, Line_No, Type, No_, Description, Unit_of_Measure,
                                   Quantity, Direct_Unit_Cost, Location_Code, Quantity_Received, Quantity_Invoiced,
                                   Qty_to_Receive, Qty_to_Invoice, Expected_Receipt_Date, Item_Type, Product_Group_Code)
    VALUES ('Order', 'TEST-PO-TODAY', 10000, 'Item', 'ITEM001', N'Test Item - filtr', 'KS',
            10, 100, 'SKLAD1', 0, 0, 10, 10, @today, 'Inventory', 'BMW');

IF NOT EXISTS (SELECT 1 FROM dbo.Purchase_Line WHERE Document_Type='Order' AND Document_No='TEST-PO-TODAY' AND Line_No=20000)
    INSERT INTO dbo.Purchase_Line (Document_Type, Document_No, Line_No, Type, No_, Description, Unit_of_Measure,
                                   Quantity, Direct_Unit_Cost, Location_Code, Quantity_Received, Quantity_Invoiced,
                                   Qty_to_Receive, Qty_to_Invoice, Expected_Receipt_Date, Item_Type, Product_Group_Code)
    VALUES ('Order', 'TEST-PO-TODAY', 20000, 'Item', 'TESTPART2', N'Test díl - brzdové destičky', 'KS',
            5, 250, 'SKLAD1', 0, 0, 5, 5, @today, 'Inventory', 'BMW');

-- Nákupní objednávka, která měla přijít včera a nepřišla
IF NOT EXISTS (SELECT 1 FROM dbo.Purchase_Header WHERE Document_Type='Order' AND No_='TEST-PO-LATE')
    INSERT INTO dbo.Purchase_Header (Document_Type, No_, Buy_from_Vendor_No, Buy_from_Vendor_Name, Posting_Date,
                                     Document_Date, Location_Code, Status, Expected_Receipt_Date)
    VALUES ('Order', 'TEST-PO-LATE', 'V0002', N'Test dodavatel 2', @yesterday, @yesterday, 'SKLAD1', 'Draft', @yesterday);

IF NOT EXISTS (SELECT 1 FROM dbo.Purchase_Line WHERE Document_Type='Order' AND Document_No='TEST-PO-LATE' AND Line_No=10000)
    INSERT INTO dbo.Purchase_Line (Document_Type, Document_No, Line_No, Type, No_, Description, Unit_of_Measure,
                                   Quantity, Direct_Unit_Cost, Location_Code, Quantity_Received, Quantity_Invoiced,
                                   Qty_to_Receive, Qty_to_Invoice, Expected_Receipt_Date, Item_Type, Product_Group_Code)
    VALUES ('Order', 'TEST-PO-LATE', 10000, 'Item', 'ITEM001', N'Test Item - filtr', 'KS',
            3, 100, 'SKLAD1', 0, 0, 3, 3, @yesterday, 'Inventory', 'BMW');

-- Prodejní objednávka, kterou sklad pokryje po zaúčtování příjmu
IF NOT EXISTS (SELECT 1 FROM dbo.Sales_Invoice_Header WHERE Document_Type='Order' AND Document_No='TEST-SO-COV')
    INSERT INTO dbo.Sales_Invoice_Header (Document_Type, Document_No, Customer_No, Sell_to_Customer_Name, Posting_Date,
                                          Document_Date, Location_Code, Status, Promised_Delivery_Date)
    VALUES ('Order', 'TEST-SO-COV', 'C00012', N'PartsEU s.r.o.', @today, @today, 'SKLAD1', 'Draft', @today);

IF NOT EXISTS (SELECT 1 FROM dbo.Sales_Invoice_Line WHERE Document_Type='Order' AND Document_No='TEST-SO-COV' AND Line_No=10000)
    INSERT INTO dbo.Sales_Invoice_Line (Document_Type, Document_No, Line_No, Type, No_, Description, Quantity,
                                        Unit_Price, Product_Group_Code, Location_Code, Unit_of_Measure)
    VALUES ('Order', 'TEST-SO-COV', 10000, 'Item', 'ITEM001', N'Test Item - filtr', 2, 180, 'BMW', 'SKLAD1', 'KS');

-- Prodejní objednávka na díl, který skladem není
IF NOT EXISTS (SELECT 1 FROM dbo.Sales_Invoice_Header WHERE Document_Type='Order' AND Document_No='TEST-SO-WAIT')
    INSERT INTO dbo.Sales_Invoice_Header (Document_Type, Document_No, Customer_No, Sell_to_Customer_Name, Posting_Date,
                                          Document_Date, Location_Code, Status, Promised_Delivery_Date)
    VALUES ('Order', 'TEST-SO-WAIT', 'C00006', N'Asseco Central Europe, a.s.', @today, @today, 'SKLAD1', 'Draft', @today);

IF NOT EXISTS (SELECT 1 FROM dbo.Sales_Invoice_Line WHERE Document_Type='Order' AND Document_No='TEST-SO-WAIT' AND Line_No=10000)
    INSERT INTO dbo.Sales_Invoice_Line (Document_Type, Document_No, Line_No, Type, No_, Description, Quantity,
                                        Unit_Price, Product_Group_Code, Location_Code, Unit_of_Measure)
    VALUES ('Order', 'TEST-SO-WAIT', 10000, 'Item', 'TESTPART2', N'Test díl - brzdové destičky', 5, 420, 'BMW', 'SKLAD1', 'KS');

-- Prodejní objednávka slíbená na včerejšek - patří do pruhu "Po termínu"
IF NOT EXISTS (SELECT 1 FROM dbo.Sales_Invoice_Header WHERE Document_Type='Order' AND Document_No='TEST-SO-LATE')
    INSERT INTO dbo.Sales_Invoice_Header (Document_Type, Document_No, Customer_No, Sell_to_Customer_Name, Posting_Date,
                                          Document_Date, Location_Code, Status, Promised_Delivery_Date)
    VALUES ('Order', 'TEST-SO-LATE', 'C00007', N'jack sparrow', @yesterday, @yesterday, 'SKLAD1', 'Draft', @yesterday);

IF NOT EXISTS (SELECT 1 FROM dbo.Sales_Invoice_Line WHERE Document_Type='Order' AND Document_No='TEST-SO-LATE' AND Line_No=10000)
    INSERT INTO dbo.Sales_Invoice_Line (Document_Type, Document_No, Line_No, Type, No_, Description, Quantity,
                                        Unit_Price, Product_Group_Code, Location_Code, Unit_of_Measure)
    VALUES ('Order', 'TEST-SO-LATE', 10000, 'Item', 'ITEM001', N'Test Item - filtr', 1, 180, 'BMW', 'SKLAD1', 'KS');

COMMIT TRANSACTION;
GO

SELECT 'PO' AS Doklad, No_ AS Cislo, Expected_Receipt_Date AS Termin FROM dbo.Purchase_Header WHERE No_ LIKE 'TEST-%'
UNION ALL
SELECT 'SO', Document_No, Promised_Delivery_Date FROM dbo.Sales_Invoice_Header WHERE Document_No LIKE 'TEST-%';
GO
