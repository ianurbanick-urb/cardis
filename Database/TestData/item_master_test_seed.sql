USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    item_master_test_seed.sql

    A readable handful of catalogue parts to click through: two makes, a superseded brake
    disc that points at its replacement, and a price list with history - an older price
    that has already ended and the one in force now, in both categories.

    Idempotent: every row is MERGEd on its key, so running it again refreshes the values
    instead of duplicating or failing. Nothing is deleted.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i item_master_test_seed.sql
*/

SET XACT_ABORT ON;

-- ============================================================================
-- Parts
-- ============================================================================

MERGE dbo.Item_Master AS target
USING (VALUES
    -- BMW
    ('BMW', '11427566327', N'Olejový filtr',        N'motor N47/N57',     N'FILTR OLEJ BMW N47',
     'KS', '0100', 'BMW', '21', NULL,          NULL,          1.00, 0.28, 0.35,
     N'3 (E90), 5 (F10), X3 (F25)', 'V0002', 0),
    ('BMW', '34116794300', N'Brzdové kotouče př.',  N'ventilované 330 mm', N'KOTOUC BRZDA PREDNI BMW',
     'SADA', '0200', 'BMW', '21', '34116888000', NULL,        1.00, 11.40, 12.20,
     N'3 (F30), 4 (F32)',          'V0002', 0),
    ('BMW', '34116888000', N'Brzdové kotouče př.',  N'ventilované 330 mm, nový typ', N'KOTOUC BRZDA PREDNI BMW N',
     'SADA', '0200', 'BMW', '21', NULL,          NULL,        1.00, 11.10, 11.90,
     N'3 (F30), 4 (F32)',          'V0002', 0),
    -- Blocked on purpose: it must not be offered by any lookup.
    ('BMW', '07119904553', N'Podložka',             N'vyřazeno z prodeje', N'PODLOZKA BMW',
     'KS', '0900', 'BMW', '21', NULL,          NULL,          10.00, 0.01, 0.01,
     N'univerzální',               'V0002', 1),
    -- Mercedes-Benz
    ('MB',  'A0001802609', N'Olejový filtr',        N'motor OM654',       N'FILTR OLEJ MB OM654',
     'KS', '0100', NULL,  '21', NULL,          NULL,          1.00, 0.31, 0.38,
     N'C (W206), E (W214)',        'V0003', 0),
    ('MB',  'A0004208720', N'Brzdové destičky př.', N'se snímačem',       N'DESTICKY BRZDA PREDNI MB',
     'SADA', '0200', NULL, '21', NULL,         'A0004205100',  1.00, 2.95, 3.20,
     N'C (W206)',                  'V0003', 0),
    ('MB',  'A0004205100', N'Brzdové destičky př.', N'bez snímače',       N'DESTICKY BRZDA PREDNI MB B',
     'SADA', '0200', NULL, '21', NULL,          NULL,          1.00, 2.90, 3.15,
     N'C (W206)',                  'V0003', 0)
) AS source (Make_Code, No_, Description, Description_2, Search_Description,
             Base_Unit_of_Measure, Item_Group, Product_Group, VAT_Group,
             Replaced_No, Alternative_No, Minimum_Quantity, Weight, Gross_Weight,
             Vehicle_Type, Vendor_No, Blocked)
ON target.Make_Code = source.Make_Code AND target.No_ = source.No_
WHEN MATCHED THEN
    UPDATE SET Description = source.Description,
               Description_2 = source.Description_2,
               Search_Description = source.Search_Description,
               Base_Unit_of_Measure = source.Base_Unit_of_Measure,
               Item_Group = source.Item_Group,
               Product_Group = source.Product_Group,
               VAT_Group = source.VAT_Group,
               Replaced_No = source.Replaced_No,
               Alternative_No = source.Alternative_No,
               Minimum_Quantity = source.Minimum_Quantity,
               Weight = source.Weight,
               Gross_Weight = source.Gross_Weight,
               Vehicle_Type = source.Vehicle_Type,
               Vendor_No = source.Vendor_No,
               Blocked = source.Blocked,
               Last_Date_Modified = CAST(GETDATE() AS DATE)
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Make_Code, No_, Description, Description_2, Search_Description,
            Base_Unit_of_Measure, Item_Group, Product_Group, VAT_Group,
            Replaced_No, Alternative_No, Minimum_Quantity, Weight, Gross_Weight,
            Vehicle_Type, Vendor_No, Blocked, Last_Date_Modified)
    VALUES (source.Make_Code, source.No_, source.Description, source.Description_2,
            source.Search_Description, source.Base_Unit_of_Measure, source.Item_Group,
            source.Product_Group, source.VAT_Group, source.Replaced_No, source.Alternative_No,
            source.Minimum_Quantity, source.Weight, source.Gross_Weight, source.Vehicle_Type,
            source.Vendor_No, source.Blocked, CAST(GETDATE() AS DATE));
GO

-- ============================================================================
-- Price list: a closed historical row and the open one in force, per category
-- ============================================================================

MERGE dbo.Item_Master_Price AS target
USING (VALUES
    ('BMW', '11427566327', 'LIST',   '2024-01-01', '2025-12-31',  289.00, 1.00),
    ('BMW', '11427566327', 'LIST',   '2026-01-01', NULL,          319.00, 1.00),
    ('BMW', '11427566327', 'DEALER', '2024-01-01', '2025-12-31',  198.00, 1.00),
    ('BMW', '11427566327', 'DEALER', '2026-01-01', NULL,          221.00, 1.00),

    ('BMW', '34116888000', 'LIST',   '2026-01-01', NULL,         4890.00, 1.00),
    ('BMW', '34116888000', 'DEALER', '2026-01-01', NULL,         3415.00, 1.00),

    ('MB',  'A0001802609', 'LIST',   '2025-06-01', '2026-05-31',  402.00, 1.00),
    ('MB',  'A0001802609', 'LIST',   '2026-06-01', NULL,          437.00, 1.00),
    ('MB',  'A0001802609', 'DEALER', '2026-06-01', NULL,          298.00, 1.00),

    -- Quoted per hundred, so the card shows a unit price of 3.45 beside it.
    ('MB',  'A0004205100', 'LIST',   '2026-01-01', NULL,          345.00, 100.00)
) AS source (Make_Code, Item_No, Item_Price_Category, Valid_From_Date, Valid_To_Date,
             Price, Qty_per_Price_Indication)
ON target.Make_Code = source.Make_Code
   AND target.Item_No = source.Item_No
   AND target.Item_Price_Category = source.Item_Price_Category
   AND target.Valid_From_Date = source.Valid_From_Date
WHEN MATCHED THEN
    UPDATE SET Valid_To_Date = source.Valid_To_Date,
               Price = source.Price,
               Qty_per_Price_Indication = source.Qty_per_Price_Indication
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Make_Code, Item_No, Item_Price_Category, Valid_From_Date, Valid_To_Date,
            Price, Qty_per_Price_Indication)
    VALUES (source.Make_Code, source.Item_No, source.Item_Price_Category,
            source.Valid_From_Date, source.Valid_To_Date, source.Price,
            source.Qty_per_Price_Indication);
GO

SELECT Make_Code, No_, Description, Replaced_No, Alternative_No, Blocked
FROM dbo.Item_Master
WHERE No_ NOT LIKE 'GEN-%'
ORDER BY Make_Code, No_;

SELECT Make_Code, Item_No, Item_Price_Category, Valid_From_Date, Valid_To_Date, Price
FROM dbo.Item_Master_Price
ORDER BY Make_Code, Item_No, Item_Price_Category, Valid_From_Date;
GO
