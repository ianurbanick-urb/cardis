/*
    004_AddItemApplicationEntryAndSalesLocation.sql

    Adds:
      - Sales_Invoice_Line.Location_Code (needed so a Sales Invoice line knows which
        location to consume stock from - FIFO is keyed on Item_No + Location_Code).
      - FK constraints on Item_Application_Entry -> Item_Ledger_Entry.

    Note: Item_Application_Entry itself already existed in CARDIS_test (empty, no FKs)
    with columns Entry_No, Inbound_Entry_No, Outbound_Entry_No, Quantity, Cost_Amount -
    this script does NOT create it or add columns, only wires up the two missing FKs to
    Item_Ledger_Entry (one per consumed layer, one for the outbound/sale entry it was
    applied to). The Models/ItemApplicationEntry.cs C# model was written to match this
    existing shape rather than the other way around.

    Safe to re-run: every step is guarded.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Sales_Invoice_Line') AND name = 'Location_Code')
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line ADD Location_Code NVARCHAR(20) NULL;
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ItemApplicationEntry_Outbound')
BEGIN
    ALTER TABLE dbo.Item_Application_Entry
        ADD CONSTRAINT FK_ItemApplicationEntry_Outbound
        FOREIGN KEY (Outbound_Entry_No) REFERENCES dbo.Item_Ledger_Entry (Entry_No);
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ItemApplicationEntry_Inbound')
BEGIN
    ALTER TABLE dbo.Item_Application_Entry
        ADD CONSTRAINT FK_ItemApplicationEntry_Inbound
        FOREIGN KEY (Inbound_Entry_No) REFERENCES dbo.Item_Ledger_Entry (Entry_No);
END;

COMMIT TRANSACTION;
