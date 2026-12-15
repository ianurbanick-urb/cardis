USE [CARDIS_test];
GO

-- ============================================================================
-- 028 - Cenový rozdíl u faktury k příjemce
--
-- Dosud faktura s jinou cenou, než za jakou se zboží přijalo, prošla jen
-- tehdy, když se dala přecenit celá skladová vrstva. Jakmile z vrstvy něco
-- odešlo, účtování se zastavilo a rozdíl se "řešil ručně" - tedy neřešil.
-- Nově rozdíl dostane vlastní účet z matice a faktura projde vždy.
--
-- Skript je idempotentní a jde pustit opakovaně.
-- ============================================================================

BEGIN TRANSACTION;

-- ----------------------------------------------------------------------------
-- 1. Účet adjustovaných nákladů v matici nastavení účtování
-- ----------------------------------------------------------------------------
IF COL_LENGTH('dbo.General_Posting_Setup', 'Adjusted_Cost_Account') IS NULL
BEGIN
    ALTER TABLE dbo.General_Posting_Setup ADD Adjusted_Cost_Account nvarchar(20) NULL;
END;
GO

-- Stávajícím řádkům účet pořízení: rozdíl, který nikdo nerozhodl jinam, patří
-- tam, kam patřilo pořízení samo. Kdo chce zvlášť, přepíše si to v Setupu.
UPDATE dbo.General_Posting_Setup
SET Adjusted_Cost_Account = Inventory_Account
WHERE (Adjusted_Cost_Account IS NULL OR LTRIM(RTRIM(Adjusted_Cost_Account)) = '')
  AND Inventory_Account IS NOT NULL;
GO

-- ----------------------------------------------------------------------------
-- 2. Částka rozdílu na zaúčtovaném řádku faktury
--
-- Aby šlo po letech dohledat, proč se zásoby a faktura rozcházejí: na řádku
-- je vidět, kolik z jeho částky byl cenový rozdíl.
-- ----------------------------------------------------------------------------
IF COL_LENGTH('dbo.Posted_Purchase_Invoice_Line', 'Cost_Adjustment_Amount') IS NULL
BEGIN
    ALTER TABLE dbo.Posted_Purchase_Invoice_Line
        ADD Cost_Adjustment_Amount decimal(18,2) NOT NULL CONSTRAINT DF_Posted_Purchase_Invoice_Line_Cost_Adjustment_Amount DEFAULT (0);
END;
GO

-- ----------------------------------------------------------------------------
-- 3. Stránka matice v Setupu
--
-- Matice byla v databázi od začátku, ale neměla stránku - jen se naplnila
-- skriptem a dál se z ní četlo. Dostává ji teď, protože účet cenového
-- rozdílu musí jít zvolit: kam rozdíl patří, je účetní rozhodnutí, ne věc
-- toho, kdo naposledy pustil skript.
-- ----------------------------------------------------------------------------
MERGE dbo.Setup_Item AS target
USING (VALUES
    ('GEN_POSTING_SETUP', N'Matice nastavení účtování', 'GeneralPostingSetups', 'Index', 'Setup.General.View', 130)
) AS source (Code, Title, Controller, [Action], Required_Permission, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN UPDATE SET
    Title = source.Title, Controller = source.Controller, [Action] = source.[Action],
    Required_Permission = source.Required_Permission, Sort_Order = source.Sort_Order
WHEN NOT MATCHED THEN INSERT (Code, Title, Controller, [Action], Required_Permission, Sort_Order)
    VALUES (source.Code, source.Title, source.Controller, source.[Action], source.Required_Permission, source.Sort_Order);

COMMIT;
GO

-- ----------------------------------------------------------------------------
-- Kontrola
-- ----------------------------------------------------------------------------
SELECT General_Group_Code, Product_Group_Code, Inventory_Account, Adjusted_Cost_Account
FROM dbo.General_Posting_Setup
ORDER BY General_Group_Code, Product_Group_Code;
GO
