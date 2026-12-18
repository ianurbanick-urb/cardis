USE [CARDIS_test];
GO

/*  Spoustet s -f 65001 (sqlcmd -S ... -f 65001 -i tenhle_soubor.sql). Bez toho sqlcmd cte
    soubor ve spatne code page a N'...' literaly s diakritikou se ulozi poskozene - delka
    retezce pak nesedi (LEN('Obecné') ma byt 6, bez -f 65001 vyjde 7). Objeveno na tomhle
    souboru, kdyz se dlaždice v Setupu neobjevila ve spravne oblasti; oprava byla spustit
    migraci znovu s -f 65001, MERGE pak existující řádek přepsal správně.
*/

/*  Company_Information - údaje o společnosti pro tiskové doklady (výdejka jako první,
    faktura a objednávka mají následovat přes stejnou ICompanyInfoService).

    Jeden řádek, podle BC konvence: Primary_Key nvarchar(10), jediná platná hodnota je ''.
    Bez cizích klíčů - Country_Code není vázán na Country, aby šlo uložit cokoliv, i když
    číselník zemí zrovna neobsahuje přesně to, co je na vizitce. Naming s podtržítky, jako
    novější tabulky (Sales_Invoice_Header a dál), ne jako stará BC schémata bez nich.
*/

IF OBJECT_ID('dbo.Company_Information', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Company_Information
    (
        Primary_Key          nvarchar(10)  NOT NULL CONSTRAINT PK_Company_Information PRIMARY KEY,
        Name                  nvarchar(100) NULL,
        Name_2                nvarchar(100) NULL,
        Address               nvarchar(200) NULL,
        Address_2             nvarchar(100) NULL,
        Post_Code             nvarchar(20)  NULL,
        City                  nvarchar(100) NULL,
        Country_Code          nvarchar(10)  NULL,
        Registration_No       nvarchar(20)  NULL,
        VAT_Registration_No   nvarchar(20)  NULL,
        Phone_No              nvarchar(30)  NULL,
        Email                 nvarchar(100) NULL,
        Home_Page             nvarchar(200) NULL,
        Bank_Name             nvarchar(100) NULL,
        Bank_Account_No       nvarchar(50)  NULL,
        Swift_Code            nvarchar(20)  NULL,
        Registry_Note         nvarchar(200) NULL,
        -- Cesta pod wwwroot (např. "uploads/logo.png"), ne obrázek samotný - jednoduché
        -- řešení, které stejně dobře poslouží i HTML->PDF převodu (<img src="...">),
        -- bez nutnosti ukládat binární data a bez vlastního upload endpointu.
        Logo_Path             nvarchar(260) NULL
    );
    PRINT 'Company_Information vytvorena.';
END
ELSE PRINT 'Company_Information uz existuje';
GO

/*  Jediný platný záznam, prázdný - karta ho jen upravuje, nikdy nezakládá nový řádek. */
IF NOT EXISTS (SELECT 1 FROM dbo.Company_Information WHERE Primary_Key = '')
BEGIN
    INSERT INTO dbo.Company_Information (Primary_Key)
    VALUES ('');
    PRINT 'Company_Information: prazdny zaznam zalozen.';
END
ELSE PRINT 'Company_Information: zaznam uz existuje';
GO

-- ============================================================================
-- Prava a dlazdice v Setupu
-- ============================================================================

MERGE dbo.Permission AS target
USING (VALUES
    ('Setup.Company.View', N'Nastavení', N'Údaje o společnosti - zobrazení', 90),
    ('Setup.Company.Edit', N'Nastavení', N'Údaje o společnosti - úpravy',    91)
) AS source (Code, Area, Description, Sort_Order)
ON target.Code = source.Code
WHEN MATCHED THEN
    UPDATE SET Area = source.Area, Description = source.Description, Sort_Order = source.Sort_Order
WHEN NOT MATCHED BY TARGET THEN
    INSERT (Code, Area, Description, Sort_Order)
    VALUES (source.Code, source.Area, source.Description, source.Sort_Order);
GO

-- ADMIN dostává všechno, jak žádá zadání - jiné role zatím žádnou z obou práv nemají.
INSERT INTO dbo.Role_Permission (Role_Code, Permission_Code)
SELECT 'ADMIN', p.Code
FROM dbo.Permission p
WHERE p.Code IN ('Setup.Company.View', 'Setup.Company.Edit')
  AND NOT EXISTS (SELECT 1 FROM dbo.Role_Permission r
                  WHERE r.Role_Code = 'ADMIN' AND r.Permission_Code = p.Code);
GO

MERGE dbo.Setup_Item AS target
USING (VALUES
    ('COMPANY_INFO', N'Obecné', N'Údaje o společnosti',
     N'Název, adresa, IČ, DIČ a kontakt - tisknou se na výdejky, faktury a objednávky.',
     'Company', 'Index', 10, 'Setup.Company.View')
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

PRINT '036_AddCompanyInformation.sql hotovo.';
