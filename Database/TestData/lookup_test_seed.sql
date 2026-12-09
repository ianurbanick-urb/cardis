USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- Data for walking the lookup element: something blocked that must not be offered, and a
-- second make with its own models so the make-narrows-model filter has something to prove.
-- Idempotent - re-running resets these rows and leaves everything else alone.

IF NOT EXISTS (SELECT 1 FROM dbo.Item WHERE Code = 'TEST-BLOCKED')
BEGIN
    INSERT INTO dbo.Item (Code, Description, Product_Group, VAT_Group, Unit_Cost, Item_Type, Base_Unit_of_Measure, Blocked)
    VALUES ('TEST-BLOCKED', 'Test blokovany dil', 'BMW', '21', 50.00, 'Inventory', 'KS', 1);
END;

UPDATE dbo.Item SET Blocked = 1 WHERE Code = 'TEST-BLOCKED';

-- Models of the second make, so picking MB offers these and not the BMW ones.
IF NOT EXISTS (SELECT 1 FROM dbo.Model WHERE Code = 'W206')
BEGIN
    INSERT INTO dbo.Model (Code, Description, Make, Product_Group, VAT_Group)
    VALUES ('W206', 'Mercedes-Benz C-Class', 'MB', 'BMW', '21');
END;

IF NOT EXISTS (SELECT 1 FROM dbo.Model WHERE Code = 'W214')
BEGIN
    INSERT INTO dbo.Model (Code, Description, Make, Product_Group, VAT_Group)
    VALUES ('W214', 'Mercedes-Benz E-Class', 'MB', 'BMW', '21');
END;
GO

SELECT 'blokovane zbozi' AS Kontrola, Code, Description, Blocked FROM dbo.Item WHERE Blocked = 1;
SELECT 'modely' AS Kontrola, Code, Description, Make FROM dbo.Model ORDER BY Make, Code;
GO
