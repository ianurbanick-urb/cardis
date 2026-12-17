USE [CARDIS_test];
GO
-- 033 - Sleva v procentech na řádku prodejního dokladu
--
-- Nová kostra karty prodejní objednávky má v tabulce řádků sloupec "Sleva %".
-- Nákupní řádek takový sloupec už nese (Purchase_Line.Line_Discount_Percent,
-- decimal(18,2), NULL) - prodejní ne, takže by se sloupec neměl odkud plnit.
--
-- Typ je proto převzatý z nákupního řádku, nikoli vymyšlený. Prázdná hodnota
-- znamená "bez slevy", takže se žádný stávající řádek nijak nepřepočítá:
-- Line_Amount = Quantity * Unit_Price zůstává pro NULL i pro nulu stejné.

IF COL_LENGTH(N'dbo.Sales_Invoice_Line', N'Line_Discount_Percent') IS NULL
BEGIN
    ALTER TABLE dbo.Sales_Invoice_Line ADD Line_Discount_Percent DECIMAL(18,2) NULL;
END;
GO

-- Zaúčtovaný řádek si slevu ponechává: bez toho by se z faktury nedalo dohledat,
-- proč je částka nižší než množství krát cena.
IF COL_LENGTH(N'dbo.Posted_Sales_Invoice_Line', N'Line_Discount_Percent') IS NULL
BEGIN
    ALTER TABLE dbo.Posted_Sales_Invoice_Line ADD Line_Discount_Percent DECIMAL(18,2) NULL;
END;
GO
