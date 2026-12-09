USE [CARDIS_test];
GO

/*
    015_AddSetupItems.sql

    Setup becomes one menu item leading to a hub of tiles, instead of a menu group that grows
    by one line with every settings page.

    New table
      - Setup_Item: one tile of the hub (Setup/Index), grouped by Area. Adding a settings page
        to the hub is a row here, the same way Menu_Item works for the left menu.

    New column
      - Menu_Item.Hidden: the page keeps its Menu_Item row and its role assignments, but the
        left menu does not draw it. The settings pages are reached from the hub now, so this
        is how they leave the menu without deleting anything.

    Seeded are only the settings pages that exist in the project today. The areas that have no
    page yet (Účetnictví, Prodej, Nákup, Sklad) are seeded empty on purpose - the hub shows an
    area only when it has a tile.

    Run it with sqlcmd -f 65001: it contains Czech captions and is saved as UTF-8.
    Only CREATE / ALTER, guarded INSERT and updates of captions - nothing is dropped or
    deleted, and the script can be run as often as needed.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.Setup_Item', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Setup_Item
    (
        Code        NVARCHAR(30) NOT NULL PRIMARY KEY,
        Area        NVARCHAR(30) NULL,
        Title       NVARCHAR(100) NULL,
        Description NVARCHAR(200) NULL,
        Controller  NVARCHAR(50) NULL,
        Action      NVARCHAR(50) NULL,
        Sort_Order  INT NOT NULL CONSTRAINT DF_SetupItem_SortOrder DEFAULT (0)
    );
END;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Menu_Item') AND name = 'Hidden')
BEGIN
    ALTER TABLE dbo.Menu_Item ADD Hidden BIT NOT NULL CONSTRAINT DF_MenuItem_Hidden DEFAULT (0);
END;

COMMIT TRANSACTION;
GO

-- ============================================================================
-- The hub's tiles - only pages that exist
-- ============================================================================

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('NO_SERIES',       N'Obecné',  N'Číselné řady',            N'Řady čísel dokladů, jejich rozsah a poslední použité číslo.', 'NumberSeries',  'Index', 110),
    ('NO_SERIES_SETUP', N'Obecné',  N'Přiřazení číselných řad', N'Která řada se použije pro který druh dokladu.',               'NoSeriesSetup', 'Index', 120),
    ('MAKES',           N'Vozidla', N'Značky',                  N'Značky vozidel a jejich modely.',                             'Makes',         'Index', 610),
    ('ROLE_MENU',       N'Systém',  N'Role a menu',             N'Co která role vidí v levém menu.',                            'RoleMenu',      'Index', 710)
) AS source (Code, Area, Title, Description, Controller, Action, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area,
               Title = source.Title,
               Description = source.Description,
               Controller = source.Controller,
               Action = source.Action,
               Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Title, Description, Controller, Action, Sort_Order)
    VALUES (source.Code, source.Area, source.Title, source.Description,
            source.Controller, source.Action, source.Sort_Order);
GO

-- ============================================================================
-- The Setup group collapses to the single "Setup" item that opens the hub.
-- The rows and their role assignments stay, they are just not drawn any more.
-- ============================================================================

UPDATE dbo.Menu_Item
SET Hidden = 1
WHERE Code IN ('NO_SERIES', 'NO_SERIES_SETUP', 'ROLE_MENU')
  AND Hidden = 0;

UPDATE dbo.Menu_Item
SET Title = N'Setup',
    Icon = 'bi-gear',
    Group_Name = NULL
WHERE Code = 'SETUP';
GO

SELECT Code, Area, Title FROM dbo.Setup_Item ORDER BY Sort_Order;
SELECT Code, Group_Name, Title, Hidden FROM dbo.Menu_Item WHERE Group_Name = N'Setup' ORDER BY Sort_Order;
GO
