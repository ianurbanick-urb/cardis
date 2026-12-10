USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    master_value_convert_test_seed.sql

    TEST DATA for the conversion table. Not a migration and not settings anybody should
    rely on - it exists so that the conversion rules have something to fire on and so the
    verification has a before and after.

    The conversions, as specified:
      BMW  Product_Group : 'BMW-OEM' -> 'BMW'
      BMW  Item_Category : derived from Item_Group, 'A' -> 'DILY', 'B' -> 'OLEJE'

    And one more, written for EVERY make, so that "a make's own conversion wins" has
    something to win against:
      ''   Item_Category : derived from Item_Group, 'A' -> '9'

    Two things have to exist for those to mean anything, and they are seeded here too
    rather than in a migration, because both are only needed by this test:

      Item_Category code OLEJE, because a conversion naming a code the code table does not
      hold is refused when it is saved - so seeding the rule without the code would seed
      something the application itself considers broken.

      One BMW catalogue row carrying Product_Group 'BMW-OEM'. The real catalogue in this
      database spells that group '1', 'BMW' and a few digits, never 'BMW-OEM', so without
      this the first rule would never fire. 11317504451 is the row used; its catalogue
      group is put back to '1' by the cleanup block at the bottom, which is commented out.

    Idempotent: MERGE throughout, named UPDATEs, run as often as you like.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i master_value_convert_test_seed.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;
GO

-- ------------------------------------------------- the code the conversion points at

MERGE dbo.Item_Category AS target
USING (VALUES
    ('OLEJE', N'Oleje a kapaliny')
) AS source (Code, Description)
ON target.Code = source.Code
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Description) VALUES (source.Code, source.Description);
GO

-- ------------------------------------------------- something for the rule to fire on

UPDATE dbo.Item_Master
SET Product_Group = 'BMW-OEM'
WHERE Make_Code = 'BMW' AND No_ = '11317504451';
GO

-- ------------------------------------------------- the conversions themselves

MERGE dbo.Master_Value_Convert AS target
USING (VALUES
    -- The catalogue's own name for the group, translated to the dealer's.
    ('BMW', 'Item', 'Product_Group', '',           'BMW-OEM', 'BMW'),
    -- The category is not in the catalogue at all; it is read off the group of parts.
    ('BMW', 'Item', 'Item_Category', 'Item_Group', 'A',       'DILY'),
    ('BMW', 'Item', 'Item_Category', 'Item_Group', 'B',       'OLEJE'),
    -- Written for every make, and deliberately disagreeing with BMW's row above.
    ('',    'Item', 'Item_Category', 'Item_Group', 'A',       '9')
) AS source (Make_Code, Record_Type, Field_Name, Source_Field, Master_Value, Converted_Value)
ON target.Make_Code = source.Make_Code
   AND target.Record_Type = source.Record_Type
   AND target.Field_Name = source.Field_Name
   AND target.Source_Field = source.Source_Field
   AND target.Master_Value = source.Master_Value
WHEN MATCHED THEN
    UPDATE SET Converted_Value = source.Converted_Value
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Make_Code, Record_Type, Field_Name, Source_Field, Master_Value, Converted_Value)
    VALUES (source.Make_Code, source.Record_Type, source.Field_Name,
            source.Source_Field, source.Master_Value, source.Converted_Value);
GO

SELECT Make_Code, Record_Type, Field_Name, Source_Field, Master_Value, Converted_Value
FROM dbo.Master_Value_Convert
ORDER BY Record_Type, Make_Code DESC, Field_Name, Master_Value;

SELECT No_, Product_Group, Item_Group
FROM dbo.Item_Master
WHERE Make_Code = 'BMW' AND No_ IN ('11317504451', '32416791447');
GO

/*
    Cleanup, if this test data is no longer wanted:

    DELETE FROM dbo.Master_Value_Convert WHERE Record_Type = 'Item';
    UPDATE dbo.Item_Master SET Product_Group = '1'
    WHERE Make_Code = 'BMW' AND No_ = '11317504451';
    DELETE FROM dbo.Item_Category WHERE Code = 'OLEJE';
*/

PRINT 'master_value_convert_test_seed.sql hotovo.';
GO
