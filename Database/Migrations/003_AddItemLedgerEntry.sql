/*
    003_AddItemLedgerEntry.sql

    Adds Item_Ledger_Entry, written by PurchaseInvoicePostingService.PostAsync for every
    Purchase Invoice line of Type = 'Item' whose Item.Item_Type = 'Inventory' (Service items
    and Vehicle/Model/Account lines do not get a ledger entry).

    Safe to re-run: every step is guarded.

    Note: the table/FKs are created as separate statements (CREATE TABLE without inline FKs,
    then ALTER TABLE ADD CONSTRAINT) rather than one CREATE TABLE with inline FOREIGN KEY
    clauses - SQL Server can leave the table partially created with corrupted column
    widths if one of several inline FK constraints fails validation, which is exactly what
    happened the first time this script ran against CARDIS_test.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.Item_Ledger_Entry', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Item_Ledger_Entry
    (
        Entry_No           INT IDENTITY (1, 1) NOT NULL PRIMARY KEY,
        Entry_Type         NVARCHAR(20) NOT NULL,
        Item_No            NVARCHAR(20) NOT NULL,
        Location_Code      NVARCHAR(20) NOT NULL,
        Document_No        NVARCHAR(20) NOT NULL,
        Posting_Date       DATE NOT NULL,
        Quantity           DECIMAL(18, 2) NOT NULL,
        Cost_Amount        DECIMAL(18, 2) NOT NULL,
        Unit_Cost          DECIMAL(18, 2) NOT NULL,
        Remaining_Quantity DECIMAL(18, 2) NOT NULL,
        Is_Open            BIT NOT NULL
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ItemLedgerEntry_Item')
BEGIN
    ALTER TABLE dbo.Item_Ledger_Entry
        ADD CONSTRAINT FK_ItemLedgerEntry_Item
        FOREIGN KEY (Item_No) REFERENCES dbo.Item (Code);
END;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_ItemLedgerEntry_Location')
BEGIN
    ALTER TABLE dbo.Item_Ledger_Entry
        ADD CONSTRAINT FK_ItemLedgerEntry_Location
        FOREIGN KEY (Location_Code) REFERENCES dbo.Location (Code);
END;

COMMIT TRANSACTION;
