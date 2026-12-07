/*
    002_AddItemTypeUnitBlocked.sql

    Adds Item.Base_Unit_of_Measure, Item.Item_Type, Item.Blocked - needed for the
    Item lookup/prefill on Purchase_Line (Type = 'Item'): Base_Unit_of_Measure feeds
    Purchase_Line.Unit_of_Measure, Item_Type drives the "Location required for
    Inventory items" rule, Blocked excludes the item from the picker.

    Safe to re-run: every step is guarded.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Item') AND name = 'Base_Unit_of_Measure')
BEGIN
    ALTER TABLE dbo.Item ADD Base_Unit_of_Measure NVARCHAR(10) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Item') AND name = 'Item_Type')
BEGIN
    ALTER TABLE dbo.Item ADD Item_Type NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Item') AND name = 'Blocked')
BEGIN
    ALTER TABLE dbo.Item ADD Blocked BIT NULL;
END;

COMMIT TRANSACTION;
