USE [CARDIS_test];
GO
-- 030 - Typ zbozi: vychozi Inventory
--
-- Zbozi zalozene z katalogu vyrobce nedostavalo zadny typ. Item_Type zustal NULL
-- a prijem ho odmitl ("neni polozka typu Inventory"), protoze prijem i vydej
-- ucutuji jen Item_Type = Inventory. Pole Item_Type v MasterFieldCatalog existuje
-- od zacatku, ale nikdo mu nedal vychozi hodnotu, takze se nemelo odkud vzit.
--
-- Tri vrstvy, aby prazdny typ uz nemohl vzniknout: vychozi hodnota v katalogu
-- poli (odtud ji bere zakladani z masteru), DEFAULT na sloupci (odtud ji bere
-- kazdy INSERT, ktery typ neuvadi) a dorovnani stavajicich radku.

-- 1) Vychozi hodnota pro vsechny znacky. Make_Code = '' je v teto tabulce
--    "pro vsechny znacky", jak uz to maji Base_Unit_of_Measure a Item_Category.
IF NOT EXISTS (SELECT 1 FROM dbo.Master_Default
               WHERE Make_Code = N'' AND Record_Type = N'Item' AND Field_Name = N'Item_Type')
BEGIN
    INSERT INTO dbo.Master_Default (Make_Code, Record_Type, Field_Name, Default_Value)
    VALUES (N'', N'Item', N'Item_Type', N'Inventory');
END
GO

-- 2) DEFAULT na sloupci. Chrani cesty, ktere jdou mimo aplikaci - seedy, importy,
--    rucni INSERT - a ktere by jinak nechaly NULL.
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = 'DF_Item_Item_Type')
BEGIN
    ALTER TABLE dbo.Item ADD CONSTRAINT DF_Item_Item_Type DEFAULT N'Inventory' FOR Item_Type;
END
GO

-- 3) Dorovnani stavajicich radku. Jen prazdne: zbozi, ktere nekdo zamerne oznacil
--    jako Service nebo jinak neskladove, zustava, jak je.
UPDATE dbo.Item
SET Item_Type = N'Inventory'
WHERE Item_Type IS NULL OR LTRIM(RTRIM(Item_Type)) = N'';
GO
