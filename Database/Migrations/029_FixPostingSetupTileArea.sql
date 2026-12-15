USE [CARDIS_test];
GO
-- 029 - Matice nastavení účtování: dlaždice bez oblasti
--
-- Skript 028 dlaždici založil bez Area. Rozcestník seskupuje dlaždice podle
-- oblasti, takže jediná dlaždice s NULL skončila ve vlastní sekci bez nadpisu.
-- Oblast "Účetnictví" je v SetupItem.Areas vyjmenovaná od začátku a žádnou
-- dlaždici zatím neměla - matice účtů je přesně to, co do ní patří.
UPDATE dbo.Setup_Item
SET Area = N'Účetnictví'
WHERE Code = 'GEN_POSTING_SETUP'
  AND (Area IS NULL OR LTRIM(RTRIM(Area)) = '');
GO
-- 028 dlaždici nedalo ani popis; jako jediná v rozcestníku byla bez něj.
UPDATE dbo.Setup_Item
SET Description = N'Účty tržeb, nákladů, zásob a cenových rozdílů podle skupiny partnera a zboží.'
WHERE Code = 'GEN_POSTING_SETUP'
  AND (Description IS NULL OR LTRIM(RTRIM(Description)) = '');
GO
