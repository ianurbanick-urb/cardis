USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    023_AddMasterDefaults.sql

    Groundwork for creating records out of the manufacturers' master catalogues. The
    catalogue says what a part is called and what it costs; it says nothing about how this
    dealer books it - which product group, which VAT group, which unit. Those answers are
    the same for every part of a make, so they belong in a settings table rather than in
    the hands of whoever happens to create the item.

    Master_Default holds one answer per make, record type and field. An empty Make_Code is
    the answer for every make, which a make of its own may override - the same "empty means
    all of them" convention the pricing tables already use, kept so that a rule covering
    everything is one row instead of a null test in every comparison.

    Record_Type is Item, Model or Labor. Only Item and Model have fields today; Labor has
    no table yet, and the field catalogue in code keeps its place empty rather than
    pretending otherwise.

    Creating the records themselves is the next phase. This script only gives the defaults
    somewhere to live.

    Seeded defaults, per the specification: KS and the spare-parts category for every make,
    and BMW's own product and VAT group. The Item_Category code DILY is seeded alongside
    them, because a default that names a code the code table does not hold would be
    refused by the very validation this feature adds.

    Idempotent: the table is created only when missing, every seed is MERGEd.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i 023_AddMasterDefaults.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ============================================================================
-- 1. The table
-- ============================================================================

IF OBJECT_ID('dbo.Master_Default', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Master_Default
    (
        Make_Code     NVARCHAR(20)  NOT NULL CONSTRAINT DF_Master_Default_Make_Code DEFAULT '',
        Record_Type   NVARCHAR(10)  NOT NULL,
        Field_Name    NVARCHAR(50)  NOT NULL,
        Default_Value NVARCHAR(100) NULL,
        CONSTRAINT PK_Master_Default PRIMARY KEY CLUSTERED (Make_Code, Record_Type, Field_Name)
    );
END
GO

-- ============================================================================
-- 2. The item category the seed names
-- ============================================================================

MERGE dbo.Item_Category AS target
USING (VALUES
    ('DILY', N'Náhradní díly')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description) VALUES (source.Code, source.Description);
GO

-- ============================================================================
-- 3. The defaults themselves
-- ============================================================================

MERGE dbo.Master_Default AS target
USING (VALUES
    -- Every make: parts are counted in pieces and booked as spare parts.
    ('',    'Item', 'Base_Unit_of_Measure', 'KS'),
    ('',    'Item', 'Item_Category',        'DILY'),
    -- BMW books its parts in its own groups.
    ('BMW', 'Item', 'Product_Group',        'BMW'),
    ('BMW', 'Item', 'VAT_Group',            '21')
) AS source (Make_Code, Record_Type, Field_Name, Default_Value)
ON target.Make_Code = source.Make_Code
   AND target.Record_Type = source.Record_Type
   AND target.Field_Name = source.Field_Name
WHEN MATCHED THEN
    UPDATE SET Default_Value = source.Default_Value
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Make_Code, Record_Type, Field_Name, Default_Value)
    VALUES (source.Make_Code, source.Record_Type, source.Field_Name, source.Default_Value);
GO

-- ============================================================================
-- 4. Permissions
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    ('Setup.MasterDefaults.View', N'Nastavení', N'Výchozí hodnoty z master - zobrazení', 652),
    ('Setup.MasterDefaults.Edit', N'Nastavení', N'Výchozí hodnoty z master - úpravy',    653)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description, Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
GO

-- Settings are the administrator's, the way every other Setup right is granted.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE p.Code IN ('Setup.MasterDefaults.View', 'Setup.MasterDefaults.Edit')
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);
GO

-- ============================================================================
-- 5. The Setup hub tile
-- ============================================================================

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('MASTER_DEFAULT', N'Sklad', N'Výchozí hodnoty pro zakládání z master',
     N'Co dostane zboží nebo model zakládaný z katalogu výrobce - podle značky.',
     'MasterDefaults', 'Index', 650, 'Setup.MasterDefaults.View')
) AS source (Code, Area, Title, Description, Controller, Action, Sort_Order, Required_Permission)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area,
               Title = source.Title,
               Description = source.Description,
               Controller = source.Controller,
               Action = source.Action,
               Sort_Order = source.Sort_Order,
               Required_Permission = source.Required_Permission
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Title, Description, Controller, Action, Sort_Order, Required_Permission)
    VALUES (source.Code, source.Area, source.Title, source.Description,
            source.Controller, source.Action, source.Sort_Order, source.Required_Permission);
GO

SELECT Make_Code, Record_Type, Field_Name, Default_Value
FROM dbo.Master_Default ORDER BY Record_Type, Make_Code, Field_Name;
GO

PRINT '023_AddMasterDefaults.sql hotovo.';
GO
