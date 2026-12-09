USE [CARDIS_test];
GO

-- AspNetUsers carries a filtered index, which SQL Server refuses to maintain
-- unless these are on; sqlcmd leaves QUOTED_IDENTIFIER off by default.
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- Test data for the Sales Order -> Sales Shipment -> Sales Invoice flow.
-- Idempotent: re-running it resets the test item, its stock layers and the two test
-- orders back to the starting state, and leaves everything else alone.

-- ---------------------------------------------------------------------------
-- The parts seller used for the walkthrough needs a branch, otherwise the
-- document lists filter everything away.
-- ---------------------------------------------------------------------------
UPDATE u
SET    Branch_ID = b.BranchID
FROM   dbo.AspNetUsers AS u
       CROSS JOIN (SELECT TOP 1 BranchID FROM dbo.Branch WHERE Code = 'PRAHA') AS b
WHERE  u.UserName = 'prodejce'
       AND u.Branch_ID IS NULL;

-- ---------------------------------------------------------------------------
-- A dedicated item, so the test never disturbs the stock of a real one.
-- ---------------------------------------------------------------------------
IF NOT EXISTS (SELECT 1 FROM dbo.Item WHERE Code = 'TEST-FIFO')
BEGIN
    INSERT INTO dbo.Item (Code, Description, Product_Group, VAT_Group, Unit_Cost, Item_Type, Base_Unit_of_Measure)
    VALUES ('TEST-FIFO', 'Test FIFO - brzdove kotouce', 'BMW', '21', 100.00, 'Inventory', 'KS');
END;

-- ---------------------------------------------------------------------------
-- Clear whatever an earlier run left behind, then lay down three stock layers at
-- different costs: 4 ks at 100 (oldest), 6 ks at 150 and 5 ks at 200. One
-- shipment can then be made to cross a layer boundary.
-- ---------------------------------------------------------------------------
DELETE FROM dbo.Item_Application_Entry
WHERE  Inbound_Entry_No IN (SELECT Entry_No FROM dbo.Item_Ledger_Entry WHERE Item_No = 'TEST-FIFO')
       OR Outbound_Entry_No IN (SELECT Entry_No FROM dbo.Item_Ledger_Entry WHERE Item_No = 'TEST-FIFO');

DELETE FROM dbo.Item_Ledger_Entry WHERE Item_No = 'TEST-FIFO';

INSERT INTO dbo.Item_Ledger_Entry
    (Entry_Type, Item_No, Location_Code, Document_No, Posting_Date, Quantity, Cost_Amount, Unit_Cost,
     Remaining_Quantity, Is_Open, Document_Line_No, Receipt_No, Branch_ID)
VALUES
    ('Purchase', 'TEST-FIFO', 'SKLAD1', 'TEST-PR-A', '2026-11-02', 4.00,  400.00, 100.00, 4.00, 1, 10000, 'TEST-PR-A', 'PRAHA'),
    ('Purchase', 'TEST-FIFO', 'SKLAD1', 'TEST-PR-B', '2026-11-20', 6.00,  900.00, 150.00, 6.00, 1, 10000, 'TEST-PR-B', 'PRAHA'),
    ('Purchase', 'TEST-FIFO', 'SKLAD1', 'TEST-PR-C', '2026-12-01', 5.00, 1000.00, 200.00, 5.00, 1, 10000, 'TEST-PR-C', 'PRAHA');

-- ---------------------------------------------------------------------------
-- Three sales orders: one to walk the whole flow on, one whose line sits at a
-- location the test user may not touch, and one that asks for more than the
-- location holds.
-- ---------------------------------------------------------------------------
DELETE FROM dbo.Sales_Shipment_Line   WHERE Order_No IN ('TEST-SHIP-01', 'TEST-SHIP-02', 'TEST-SHIP-03');
DELETE FROM dbo.Sales_Shipment_Header WHERE Order_No IN ('TEST-SHIP-01', 'TEST-SHIP-02', 'TEST-SHIP-03');
DELETE FROM dbo.Sales_Invoice_Line    WHERE Document_No IN ('TEST-SHIP-01', 'TEST-SHIP-02', 'TEST-SHIP-03');
DELETE FROM dbo.Sales_Invoice_Header  WHERE Document_No IN ('TEST-SHIP-01', 'TEST-SHIP-02', 'TEST-SHIP-03');

INSERT INTO dbo.Sales_Invoice_Header
    (Document_Type, Document_No, Posting_Date, Document_Date, Due_Date, Promised_Delivery_Date,
     Customer_No, Sell_to_Customer_Name, General_Group_Code, Branch_ID, Location_Code, Status, Amount, Amount_Including_VAT)
VALUES
    ('Order', 'TEST-SHIP-01', '2026-12-09', '2026-12-09', '2026-12-23', '2026-12-10',
     'C00013', 'dovoz vozidel CZ s.r.o.', 'TUZEMSKO', 'PRAHA', 'SKLAD1', 'Draft', 2100.00, 2541.00),
    ('Order', 'TEST-SHIP-02', '2026-12-09', '2026-12-09', '2026-12-23', '2026-12-10',
     'C00013', 'dovoz vozidel CZ s.r.o.', 'TUZEMSKO', 'PRAHA', 'SKLAD1', 'Draft', 300.00, 363.00),
    ('Order', 'TEST-SHIP-03', '2026-12-09', '2026-12-09', '2026-12-23', '2026-12-10',
     'C00013', 'dovoz vozidel CZ s.r.o.', 'TUZEMSKO', 'PRAHA', 'SKLAD1', 'Draft', 6000.00, 7260.00);

INSERT INTO dbo.Sales_Invoice_Line
    (Document_Type, Document_No, Line_No, Type, No_, Description, Location_Code, Product_Group_Code,
     Unit_of_Measure, Quantity, Unit_Price, Line_Amount, VAT_Percent, Amount_Including_VAT,
     Qty_to_Ship, Quantity_Shipped, Qty_to_Invoice, Quantity_Invoiced, Qty_Shipped_Not_Invoiced)
VALUES
    ('Order', 'TEST-SHIP-01', 10000, 'Item', 'TEST-FIFO', 'Test FIFO - brzdove kotouce', 'SKLAD1', 'BMW',
     'KS', 7.00, 300.00, 2100.00, 21.00, 2541.00, 7.00, 0.00, 0.00, 0.00, 0.00),
    -- A line parked at SKLAD2: the user running the test only has SKLAD1, so
    -- shipping it has to be refused.
    ('Order', 'TEST-SHIP-02', 10000, 'Item', 'TEST-FIFO', 'Test FIFO - brzdove kotouce', 'SKLAD2', 'BMW',
     'KS', 1.00, 300.00, 300.00, 21.00, 363.00, 1.00, 0.00, 0.00, 0.00, 0.00),
    -- 20 ks against 15 ks of stock: the shipment has to refuse it and say how
    -- much is missing.
    ('Order', 'TEST-SHIP-03', 10000, 'Item', 'TEST-FIFO', 'Test FIFO - brzdove kotouce', 'SKLAD1', 'BMW',
     'KS', 20.00, 300.00, 6000.00, 21.00, 7260.00, 20.00, 0.00, 0.00, 0.00, 0.00);
GO

SELECT 'stock layers' AS Kontrola, Entry_No, Posting_Date, Quantity, Unit_Cost, Remaining_Quantity, Is_Open
FROM   dbo.Item_Ledger_Entry WHERE Item_No = 'TEST-FIFO' ORDER BY Entry_No;

SELECT 'orders' AS Kontrola, Document_No, Status, Location_Code, Branch_ID FROM dbo.Sales_Invoice_Header
WHERE  Document_No IN ('TEST-SHIP-01', 'TEST-SHIP-02', 'TEST-SHIP-03');

SELECT 'prodejce' AS Kontrola, UserName, Branch_ID FROM dbo.AspNetUsers WHERE UserName = 'prodejce';
GO
