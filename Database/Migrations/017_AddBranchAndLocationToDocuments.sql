USE [CARDIS_test];
GO

/*
    017_AddBranchAndLocationToDocuments.sql

    Documents start belonging to a branch and a location instead of to the constants in
    BranchDefaults.

    Branch_ID is the branch code (NVARCHAR(10)), not the GUID the Branch table is keyed by:
    it is what a person reads on a document, and the same shape as every other code in the
    application. The code itself is new - Branch gets a Code column, filled with the code the
    application used as a constant until now.

    What gets the two columns
      - the document headers (sales, purchase and service: quotes, orders, invoices, credit
        memos), the goods receipt header and the posted headers,
      - the entries the posting writes: GL_Entry and Item_Ledger_Entry,
      - Location_Code is added where a header or an entry did not have it yet.

    Existing rows are filled in from the test constants (PRAHA / SKLAD1), which is what they
    were created under.

    No_Series_Setup is a new table, not a change to NoSeriesSetup: the assignment is now per
    branch and location, so one row per register is no longer enough. The old table keeps its
    rows and is not read any more - nothing is deleted here.

    Run it with sqlcmd -f 65001: it is UTF-8 and contains Czech text.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- 1. The branch gets a code
-- ============================================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Branch') AND name = 'Code')
BEGIN
    ALTER TABLE dbo.Branch ADD Code NVARCHAR(10) NULL;
END;
GO

-- The Branch table was empty: Location pointed at a branch that had no row of its own,
-- because the application carried the branch as a constant. The row is created here from
-- the branch the locations already belong to.
-- TenantID is required by the table; there is one tenant and no table to take it from, so
-- the branch gets its own id as the tenant until tenants become a thing.
INSERT INTO dbo.Branch (BranchID, TenantID, Description)
SELECT DISTINCT l.BranchID, l.BranchID, N'Praha'
FROM dbo.Location l
WHERE NOT EXISTS (SELECT 1 FROM dbo.Branch b WHERE b.BranchID = l.BranchID);

-- The branch the test data was created for; the application knew it only as a constant.
UPDATE dbo.Branch
SET Code = N'PRAHA'
WHERE Code IS NULL
  AND BranchID = (SELECT TOP 1 BranchID FROM dbo.Location WHERE Code = N'SKLAD1');

-- Any other branch gets a code derived from its name, so the column is never empty.
UPDATE dbo.Branch
SET Code = UPPER(LEFT(REPLACE(ISNULL(Description, N'BRANCH'), N' ', N''), 10))
WHERE Code IS NULL;
GO

-- ============================================================================
-- 2. Branch_ID and Location_Code on documents and entries
-- ============================================================================

DECLARE @tables TABLE (TableName SYSNAME, NeedsLocation BIT);

INSERT INTO @tables (TableName, NeedsLocation)
VALUES
    ('Sales_Invoice_Header',           0),
    ('Purchase_Header',                0),
    ('Service_Header',                 0),
    ('Purchase_Receipt_Header',        0),
    ('Posted_Sales_Invoice_Header',    1),
    ('Posted_Purchase_Invoice_Header', 1),
    ('Posted_Purchase_Invoice_Line',   1),
    ('Posted_Service_Header',          1),
    ('GL_Entry',                       1),
    ('Item_Ledger_Entry',              0);

DECLARE @table SYSNAME, @needsLocation BIT, @sql NVARCHAR(MAX);
DECLARE tables CURSOR LOCAL FAST_FORWARD FOR SELECT TableName, NeedsLocation FROM @tables;

OPEN tables;
FETCH NEXT FROM tables INTO @table, @needsLocation;

WHILE @@FETCH_STATUS = 0
BEGIN
    IF OBJECT_ID(N'dbo.' + @table, N'U') IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.' + @table) AND name = 'Branch_ID')
        BEGIN
            SET @sql = N'ALTER TABLE dbo.' + QUOTENAME(@table) + N' ADD Branch_ID NVARCHAR(10) NULL;';
            EXEC sp_executesql @sql;
        END;

        IF @needsLocation = 1
           AND NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.' + @table) AND name = 'Location_Code')
        BEGIN
            SET @sql = N'ALTER TABLE dbo.' + QUOTENAME(@table) + N' ADD Location_Code NVARCHAR(40) NULL;';
            EXEC sp_executesql @sql;
        END;
    END;

    FETCH NEXT FROM tables INTO @table, @needsLocation;
END;

CLOSE tables;
DEALLOCATE tables;

COMMIT TRANSACTION;
GO

-- ============================================================================
-- 3. Existing rows belong to the branch and location they were made under
-- ============================================================================

DECLARE @branch NVARCHAR(10) = N'PRAHA';
DECLARE @location NVARCHAR(40) = N'SKLAD1';

UPDATE dbo.Sales_Invoice_Header           SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Purchase_Header                SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Service_Header                 SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Purchase_Receipt_Header        SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Posted_Sales_Invoice_Header    SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Posted_Purchase_Invoice_Header SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Posted_Service_Header          SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.GL_Entry                       SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Item_Ledger_Entry              SET Branch_ID = @branch WHERE Branch_ID IS NULL;
UPDATE dbo.Posted_Purchase_Invoice_Line   SET Branch_ID = @branch WHERE Branch_ID IS NULL;

-- Headers that had no location at all, and the lines of the posted purchase invoice, which
-- is the only posted line table without one.
UPDATE dbo.Sales_Invoice_Header           SET Location_Code = @location WHERE Location_Code IS NULL;
UPDATE dbo.Purchase_Header                SET Location_Code = @location WHERE Location_Code IS NULL;
UPDATE dbo.Service_Header                 SET Location_Code = @location WHERE Location_Code IS NULL;
UPDATE dbo.Purchase_Receipt_Header        SET Location_Code = @location WHERE Location_Code IS NULL;
UPDATE dbo.Posted_Sales_Invoice_Header    SET Location_Code = @location WHERE Location_Code IS NULL;
UPDATE dbo.Posted_Purchase_Invoice_Header SET Location_Code = @location WHERE Location_Code IS NULL;
UPDATE dbo.Posted_Service_Header          SET Location_Code = @location WHERE Location_Code IS NULL;
UPDATE dbo.GL_Entry                       SET Location_Code = @location WHERE Location_Code IS NULL;

UPDATE line
SET Location_Code = ISNULL(line.Location_Code, @location)
FROM dbo.Posted_Purchase_Invoice_Line line
WHERE line.Location_Code IS NULL;
GO

-- ============================================================================
-- 4. Number series per branch and location
-- ============================================================================

IF OBJECT_ID(N'dbo.No_Series_Setup', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.No_Series_Setup
    (
        Branch_ID      NVARCHAR(10) NOT NULL,
        Location_Code  NVARCHAR(40) NOT NULL,
        Register_Code  NVARCHAR(60) NOT NULL,
        No_Series_Code NVARCHAR(40) NULL,
        CONSTRAINT PK_No_Series_Setup PRIMARY KEY (Branch_ID, Location_Code, Register_Code)
    );
END;
GO

-- What the single-branch setup used so far becomes the setup of PRAHA / SKLAD1.
INSERT INTO dbo.No_Series_Setup (Branch_ID, Location_Code, Register_Code, No_Series_Code)
SELECT N'PRAHA', N'SKLAD1', old.RegisterCode, old.NoSeriesCode
FROM dbo.NoSeriesSetup old
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.No_Series_Setup existing
    WHERE existing.Branch_ID = N'PRAHA'
      AND existing.Location_Code = N'SKLAD1'
      AND existing.Register_Code = old.RegisterCode);
GO

SELECT 'branches' AS What, COUNT(*) AS N FROM dbo.Branch WHERE Code IS NOT NULL
UNION ALL SELECT 'no_series_setup', COUNT(*) FROM dbo.No_Series_Setup
UNION ALL SELECT 'sales headers with branch', COUNT(*) FROM dbo.Sales_Invoice_Header WHERE Branch_ID IS NOT NULL
UNION ALL SELECT 'item ledger with branch', COUNT(*) FROM dbo.Item_Ledger_Entry WHERE Branch_ID IS NOT NULL;
GO
