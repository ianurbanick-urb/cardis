USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    item_pricing_test_seed.sql

    Enough data to watch both calculations work.

      PRICETEST1  BMW, group A : catalogue LIST 1000, DEALER 700.
                  With the rules below it comes out List 1000, Cost 700, Unit Price 1000.
      PRICETEST2  BMW, group B : catalogue LIST 1000, DEALER 700, same as the first - so
                  that the only difference between them is the group, and the group rule
                  beating the blanket one is visible rather than inferred.

    File rules for BMW (what the item card gets):
      List Price  <- LIST,   Surcharge 0 %   (all groups)
      Unit Cost   <- DEALER, Surcharge 0 %   (all groups)
      Unit Price  <- LIST,   Surcharge 0 %   (all groups)
      Unit Price  <- LIST,   Surcharge 20 %  (group B only - the specific rule)

    Sales rule: VIP pays 10 % off the list price.

    Customers: C00012 is VIP, C00013 is left without a price group so the fallback to the
    item card's own price can be seen.

    Idempotent: every row is MERGEd or inserted only when missing.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i item_pricing_test_seed.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ---------------------------------------------------------------- the parts

MERGE dbo.Item_Master AS target
USING (VALUES
    ('BMW', 'PRICETEST1', N'Zkušební díl A', N'ZKUSEBNI DIL A', 'KS', 'A'),
    ('BMW', 'PRICETEST2', N'Zkušební díl B', N'ZKUSEBNI DIL B', 'KS', 'B')
) AS source (Make_Code, No_, Description, Search_Description, Base_Unit_of_Measure, Item_Group)
ON target.Make_Code = source.Make_Code AND target.No_ = source.No_
WHEN MATCHED THEN
    UPDATE SET Description = source.Description,
               Search_Description = source.Search_Description,
               Base_Unit_of_Measure = source.Base_Unit_of_Measure,
               Item_Group = source.Item_Group
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Make_Code, No_, Description, Search_Description, Base_Unit_of_Measure, Item_Group, Blocked)
    VALUES (source.Make_Code, source.No_, source.Description, source.Search_Description,
            source.Base_Unit_of_Measure, source.Item_Group, 0);
GO

MERGE dbo.Item_Master_Price AS target
USING (VALUES
    ('BMW', 'PRICETEST1', 'LIST',   CAST('2026-01-01' AS DATE), 1000.00, 1.00),
    ('BMW', 'PRICETEST1', 'DEALER', CAST('2026-01-01' AS DATE),  700.00, 1.00),
    ('BMW', 'PRICETEST2', 'LIST',   CAST('2026-01-01' AS DATE), 1000.00, 1.00),
    ('BMW', 'PRICETEST2', 'DEALER', CAST('2026-01-01' AS DATE),  700.00, 1.00)
) AS source (Make_Code, Item_No, Item_Price_Category, Valid_From_Date, Price, Qty_per_Price_Indication)
ON target.Make_Code = source.Make_Code
   AND target.Item_No = source.Item_No
   AND target.Item_Price_Category = source.Item_Price_Category
   AND target.Valid_From_Date = source.Valid_From_Date
WHEN MATCHED THEN
    UPDATE SET Price = source.Price,
               Qty_per_Price_Indication = source.Qty_per_Price_Indication,
               Valid_To_Date = NULL
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Make_Code, Item_No, Item_Price_Category, Valid_From_Date, Valid_To_Date,
            Price, Qty_per_Price_Indication)
    VALUES (source.Make_Code, source.Item_No, source.Item_Price_Category,
            source.Valid_From_Date, NULL, source.Price, source.Qty_per_Price_Indication);
GO

-- The stock items themselves. Prices are left empty on purpose: filling them is what the
-- calculation is for, and starting from blank makes the first run say something.
MERGE dbo.Item AS target
USING (VALUES
    ('PRICETEST1', N'Zkušební díl A', 'BMW', 'A', 'BMW', '21', 'KS', 'Inventory'),
    ('PRICETEST2', N'Zkušební díl B', 'BMW', 'B', 'BMW', '21', 'KS', 'Inventory')
) AS source (Code, Description, Make_Code, Item_Group, Product_Group, VAT_Group,
             Base_Unit_of_Measure, Item_Type)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Description = source.Description,
               Make_Code = source.Make_Code,
               Item_Group = source.Item_Group,
               Product_Group = source.Product_Group,
               VAT_Group = source.VAT_Group,
               Base_Unit_of_Measure = source.Base_Unit_of_Measure,
               Item_Type = source.Item_Type,
               Blocked = 0
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description, Make_Code, Item_Group, Product_Group, VAT_Group,
            Base_Unit_of_Measure, Item_Type, Blocked)
    VALUES (source.Code, source.Description, source.Make_Code, source.Item_Group,
            source.Product_Group, source.VAT_Group, source.Base_Unit_of_Measure,
            source.Item_Type, 0);
GO

-- The parts that were already here get a make, so the rules reach them too.
UPDATE dbo.Item
SET Make_Code = 'BMW', Item_Group = COALESCE(Item_Group, 'A')
WHERE Code IN ('ITEM001', 'TEST-FIFO', 'TESTPART2', 'TEST-BLOCKED')
  AND Make_Code IS NULL;
GO

-- ------------------------------------------------- (A) rules for the item card

MERGE dbo.Item_File_Price_Calc AS target
USING (VALUES
    ('List Price', 'BMW', '',  0.00, CAST('2026-01-01' AS DATE), 'LIST',   'Surcharge',  0.00),
    ('Unit Cost',  'BMW', '',  0.00, CAST('2026-01-01' AS DATE), 'DEALER', 'Surcharge',  0.00),
    ('Unit Price', 'BMW', '',  0.00, CAST('2026-01-01' AS DATE), 'LIST',   'Surcharge',  0.00),
    -- Written for group B alone: it must win over the blanket Unit Price rule above.
    ('Unit Price', 'BMW', 'B', 0.00, CAST('2026-01-01' AS DATE), 'LIST',   'Surcharge', 20.00)
) AS source (Item_Price_Base, Make_Code, Item_Group, From_Old_Price, Valid_From_Date,
             Item_Price_Category, Calculation_Type, Factor_Percent)
ON target.Item_Price_Base = source.Item_Price_Base
   AND target.Make_Code = source.Make_Code
   AND target.Item_Group = source.Item_Group
   AND target.From_Old_Price = source.From_Old_Price
   AND target.Valid_From_Date = source.Valid_From_Date
WHEN MATCHED THEN
    UPDATE SET Item_Price_Category = source.Item_Price_Category,
               Calculation_Type = source.Calculation_Type,
               Factor_Percent = source.Factor_Percent
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Item_Price_Base, Make_Code, Item_Group, From_Old_Price, Valid_From_Date,
            Item_Price_Category, Calculation_Type, Factor_Percent)
    VALUES (source.Item_Price_Base, source.Make_Code, source.Item_Group, source.From_Old_Price,
            source.Valid_From_Date, source.Item_Price_Category, source.Calculation_Type,
            source.Factor_Percent);
GO

-- ------------------------------------------------ (B) rule for the document line

MERGE dbo.Item_Sales_Price_Calc AS target
USING (VALUES
    ('VIP', 'BMW', '', '', 0.00, CAST('2026-01-01' AS DATE), 'Unit Price', 'List Price', 0.00, 10.00)
) AS source (Item_Sales_Price_Group, Make_Code, Purch_Order_Type, Item_Group, From_Sales_Price,
             Valid_From_Date, Price_Selection, Item_Price_Base, Surcharge_Percent, Discount_Percent)
ON target.Item_Sales_Price_Group = source.Item_Sales_Price_Group
   AND target.Make_Code = source.Make_Code
   AND target.Purch_Order_Type = source.Purch_Order_Type
   AND target.Item_Group = source.Item_Group
   AND target.From_Sales_Price = source.From_Sales_Price
   AND target.Valid_From_Date = source.Valid_From_Date
   AND target.Price_Selection = source.Price_Selection
WHEN MATCHED THEN
    UPDATE SET Item_Price_Base = source.Item_Price_Base,
               Surcharge_Percent = source.Surcharge_Percent,
               Discount_Percent = source.Discount_Percent,
               Valid_To_Date = NULL,
               Item_Price_Category = NULL
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Item_Sales_Price_Group, Make_Code, Purch_Order_Type, Item_Group, From_Sales_Price,
            Valid_From_Date, Price_Selection, Item_Price_Base, Surcharge_Percent,
            Discount_Percent, Valid_To_Date, Item_Price_Category)
    VALUES (source.Item_Sales_Price_Group, source.Make_Code, source.Purch_Order_Type,
            source.Item_Group, source.From_Sales_Price, source.Valid_From_Date,
            source.Price_Selection, source.Item_Price_Base, source.Surcharge_Percent,
            source.Discount_Percent, NULL, NULL);
GO

-- ---------------------------------------------------------------- customers

UPDATE dbo.Customer SET ItemSalesPriceGroup = 'VIP'  WHERE CustomerNo = 'C00012';
UPDATE dbo.Customer SET ItemSalesPriceGroup = NULL   WHERE CustomerNo = 'C00013';
GO

SELECT Code, Description, Make_Code, Item_Group, Unit_Price, Unit_Cost, List_Price
FROM dbo.Item WHERE Code LIKE 'PRICETEST%' ORDER BY Code;

SELECT Item_Price_Base, Item_Group, Item_Price_Category, Calculation_Type, Factor_Percent
FROM dbo.Item_File_Price_Calc WHERE Make_Code = 'BMW'
ORDER BY Item_Price_Base, Item_Group;

SELECT Item_Sales_Price_Group, Price_Selection, Item_Price_Base, Discount_Percent
FROM dbo.Item_Sales_Price_Calc;
GO
