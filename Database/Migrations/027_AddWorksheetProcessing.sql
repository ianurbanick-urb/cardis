USE [CARDIS_test];
GO

-- ============================================================================
-- 027 - Zpracování sešitu požadavků na nákupní objednávky
--
-- Jen oprávnění. Tabulky ani sloupce nepřibývají: Purchase_Header i
-- Purchase_Line už Purch_Order_Type mají (skript 020) a objednávka vzniká
-- stejnou cestou jako každá jiná.
--
-- Skript je idempotentní a jde pustit opakovaně.
-- ============================================================================

BEGIN TRANSACTION;

-- ----------------------------------------------------------------------------
-- 1. Nové oprávnění
-- ----------------------------------------------------------------------------
MERGE dbo.Permission AS target
USING (VALUES
    ('Purchase.Worksheet.Process', N'Nákup', N'Sešit požadavků - zpracovat na objednávky', 157)
) AS source (Code, Area, [Description], Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, [Description] = source.[Description], Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, [Description], Sort_Order)
    VALUES (source.Code, source.Area, source.[Description], source.Sort_Order);

-- ----------------------------------------------------------------------------
-- 2. Role
--
-- Zpracování zakládá doklady, takže nejde jen o čtení: správce, manažer
-- a skladník ano, prodejce dílů ne - ten frontu plní, neobjednává z ní.
-- ADMIN dostane právo svým blanket pravidlem, MANAGER je tu vyjmenovaný,
-- protože jeho pravidlo bere jen '%.View'.
-- ----------------------------------------------------------------------------
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);

INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT source.Role_Code, source.Permission_Code
FROM (VALUES
    ('MANAGER',   'Purchase.Worksheet.Process'),
    ('WAREHOUSE', 'Purchase.Worksheet.Process'),
    -- Zpracování zakládá nákupní objednávku, takže potřebuje i právo na ni.
    -- Manažer ho dosud neměl a bez něj by mu tlačítko jen hlásilo odmítnutí.
    ('MANAGER',   'Purchase.Order.View'),
    ('MANAGER',   'Purchase.Order.Edit'),
    ('WAREHOUSE', 'Purchase.Order.View'),
    ('WAREHOUSE', 'Purchase.Order.Edit')
) AS source (Role_Code, Permission_Code)
WHERE EXISTS (SELECT 1 FROM dbo.Permission p WHERE p.Code = source.Permission_Code)
  AND NOT EXISTS (
    SELECT 1 FROM dbo.Role_Permission existing
    WHERE existing.Role_Code = source.Role_Code
      AND existing.Permission_Code = source.Permission_Code);

COMMIT TRANSACTION;
GO

-- ----------------------------------------------------------------------------
-- Kontrola
-- ----------------------------------------------------------------------------
SELECT Role_Code, Permission_Code
FROM dbo.Role_Permission
WHERE Permission_Code = 'Purchase.Worksheet.Process'
ORDER BY Role_Code;
GO
