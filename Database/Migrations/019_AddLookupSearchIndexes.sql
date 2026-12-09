USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- Every code field now suggests from /Lookup/Search, which searches the code by prefix
-- and the description by substring. The codes are already the clustered keys of their
-- tables; the description columns had nothing.
--
-- A substring search cannot seek, so these indexes are not there to turn a scan into a
-- seek. They are narrow covering indexes: the scan reads the two or three columns a
-- suggestion needs instead of the whole wide row, which on Customer and Vehicle is most
-- of the cost. Each lists in INCLUDE exactly what LookupService projects.

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Description' AND object_id = OBJECT_ID('dbo.Item'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Item_Description
        ON dbo.Item (Description)
        INCLUDE (Code, Product_Group, Blocked);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Customer_Name' AND object_id = OBJECT_ID('dbo.Customer'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Customer_Name
        ON dbo.Customer (Name)
        INCLUDE (CustomerNo, AddressID, Blocked);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Vendor_Name' AND object_id = OBJECT_ID('dbo.Vendor'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Vendor_Name
        ON dbo.Vendor (Name)
        INCLUDE (No_, AddressID, Blocked);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Vehicle_Search_Description' AND object_id = OBJECT_ID('dbo.Vehicle'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Vehicle_Search_Description
        ON dbo.Vehicle (Search_Description)
        INCLUDE (VIN, Make_Code, Model_No, License_No, Blocked);
END;
GO

-- A plate is what a service desk is handed over the counter, so it is searched as often
-- as the VIN.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Vehicle_License_No' AND object_id = OBJECT_ID('dbo.Vehicle'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Vehicle_License_No
        ON dbo.Vehicle (License_No)
        INCLUDE (VIN, Search_Description, Make_Code, Model_No, Blocked);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Chart_of_Accounts_Description' AND object_id = OBJECT_ID('dbo.Chart_of_Accounts'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Chart_of_Accounts_Description
        ON dbo.Chart_of_Accounts (Description)
        INCLUDE (Account_No, Account_Class);
END;
GO

-- This one does seek: the model lookup is normally narrowed to the make the user picked.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Model_Make' AND object_id = OBJECT_ID('dbo.Model'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Model_Make
        ON dbo.Model (Make)
        INCLUDE (Code, Description);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Post_code_City' AND object_id = OBJECT_ID('dbo.Post_code'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Post_code_City
        ON dbo.Post_code (City)
        INCLUDE (Code, CountryCode);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Labor_Description' AND object_id = OBJECT_ID('dbo.Labor'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Labor_Description
        ON dbo.Labor (Description)
        INCLUDE (Code);
END;
GO

-- The part suggestion carries stock on hand, one correlated SUM per row offered. Without
-- this it is a clustered scan of the whole ledger for each.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Item_Ledger_Entry_Item_Location' AND object_id = OBJECT_ID('dbo.Item_Ledger_Entry'))
BEGIN
    CREATE NONCLUSTERED INDEX IX_Item_Ledger_Entry_Item_Location
        ON dbo.Item_Ledger_Entry (Item_No, Location_Code)
        INCLUDE (Quantity);
END;
GO

SELECT t.name AS [Tabulka], i.name AS [Index]
FROM   sys.indexes i
       JOIN sys.tables t ON t.object_id = i.object_id
WHERE  i.name IN ('IX_Item_Description', 'IX_Customer_Name', 'IX_Vendor_Name',
                  'IX_Vehicle_Search_Description', 'IX_Vehicle_License_No',
                  'IX_Chart_of_Accounts_Description', 'IX_Model_Make', 'IX_Post_code_City',
                  'IX_Labor_Description', 'IX_Item_Ledger_Entry_Item_Location')
ORDER BY t.name, i.name;
GO
