/*
    012_AddLaborProductGroup.sql

    Gives Labor its own Product Group, the way Item already has one.

    Until now a Labor line on a sales or service document had no product group behind it, so
    the user had to type one in by hand on every line - and posting refused the document
    ("chybí Product Group Code, nelze určit účet tržeb") whenever they forgot, because the
    Sales Account comes from General Posting Setup keyed by General Group × Product Group.
    With the code on the Labor record, Add Line pulls it in automatically, exactly like it
    pulls Item.Product_Group.

    NVARCHAR(20) to match Product_group.Code - SQL Server rejects an FK between columns of
    different length.

    Existing Labor rows get NULL: fill in a product group for each one (otherwise those
    labor lines keep behaving as before and still need the group typed in per line).

    Safe to re-run: both steps are guarded.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Labor') AND name = 'Product_Group_Code')
BEGIN
    ALTER TABLE dbo.Labor ADD Product_Group_Code NVARCHAR(20) NULL;
END;

COMMIT TRANSACTION;
GO

-- Separate batch: the FK references the column added above, which the batch that adds it
-- cannot see yet.
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Labor_ProductGroup')
BEGIN
    ALTER TABLE dbo.Labor
        ADD CONSTRAINT FK_Labor_ProductGroup
        FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code);
END;
GO
