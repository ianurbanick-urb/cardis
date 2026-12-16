USE [CARDIS_test];
GO
-- 032 - Sešity požadavků na lokaci
--
-- Dosud se sešit pro rezervaci odvozoval pevnou konvencí "DILY-<lokace>",
-- zadrátovanou v RequirementWorksheet.DefaultCodeFor. Nešlo tedy mít na lokaci
-- druhý sešit pro spěchající díly, ani jeden sešit přejmenovat, aniž by si
-- rezervace začaly zakládat nový pod starým kódem.
--
-- Kód sešitu se proto stěhuje na lokaci, do dvou slotů:
--   Worksheet_Code_Stock   - kam padá běžná rezervace (Auto, Jen sešit)
--   Worksheet_Code_Urgent  - kam padá "Jen sešit - rychlý"
-- Prázdný slot znamená výchozí konvenci: DILY-<lokace>, respektive
-- RYCHLE-<lokace>. Sešit sám vzniká až při prvním použití, jako dosud.

IF COL_LENGTH(N'dbo.Location', N'Worksheet_Code_Stock') IS NULL
BEGIN
    ALTER TABLE dbo.Location ADD Worksheet_Code_Stock NVARCHAR(20) NULL;
END;
GO

IF COL_LENGTH(N'dbo.Location', N'Worksheet_Code_Urgent') IS NULL
BEGIN
    ALTER TABLE dbo.Location ADD Worksheet_Code_Urgent NVARCHAR(20) NULL;
END;
GO

-- Stávající lokace dostanou svůj dnešní sešit vepsaný natvrdo, aby se chování
-- nezměnilo ani kdyby se konvence v kódu později hnula. Rychlý slot zůstává
-- prázdný: RYCHLE-<lokace> se založí, až o něj někdo poprvé požádá.
UPDATE dbo.Location
SET Worksheet_Code_Stock = N'DILY-' + Code
WHERE ISNULL(Worksheet_Code_Stock, N'') = N''
  AND LEN(N'DILY-' + Code) <= 20;
GO

-- Lokace, jejíž kód je tak dlouhý, že se "DILY-" + kód do 20 znaků nevejde,
-- by dostala uříznutý kód a tím cizí sešit. Takové v CARDIS_test nejsou;
-- kdyby přibyly, zůstane slot prázdný a kód se musí vyplnit ručně.
IF EXISTS (SELECT 1 FROM dbo.Location WHERE ISNULL(Worksheet_Code_Stock, N'') = N'')
BEGIN
    PRINT 'POZOR: lokace bez skladoveho sesitu (prilis dlouhy kod), doplnte rucne:';
    SELECT Code FROM dbo.Location WHERE ISNULL(Worksheet_Code_Stock, N'') = N'';
END;
GO

-- Dlaždice v Setupu. Lokace se dosud spravovaly jen skriptem - stránka pro ně
-- nikdy nevznikla - a teď nesou nastavení, které potřebuje měnit obsluha.
-- Oblast Sklad a právo Setup.Inventory.View jako u Měrných jednotek a
-- Cenových kategorií, se kterými sousedí.
IF NOT EXISTS (SELECT 1 FROM dbo.Setup_Item WHERE Code = 'LOCATION')
BEGIN
    INSERT INTO dbo.Setup_Item
        (Code, Area, Title, Description, Controller, Action, Sort_Order, Required_Permission)
    VALUES
        ('LOCATION', N'Sklad', N'Lokace',
         N'Sklady a jejich sešity požadavků - kam padají rezervace, které nic nepokrylo.',
         'Locations', 'Index', 20, 'Setup.Inventory.View');
END;
GO

PRINT '032 hotovo.';
GO
