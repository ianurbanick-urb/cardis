USE [CARDIS_test];
GO

/*
    home_feed_demo_cleanup.sql

    Smaže demo data z home_feed_demo_seed.sql včetně toho, co z nich vzniklo: příjmy
    zaúčtované na objednávky TEST-* a jejich skladové pohyby. Pořadí je dané cizími klíči
    (Item_Application_Entry drží Item_Ledger_Entry).

    POZOR: tohle je jediný skript v projektu, který maže - je určený jen pro testovací
    databázi a jen pro doklady s prefixem TEST- a díl TESTPART2.

        sqlcmd -S SQL2019 -E -C -b -f 65001 -i Database\TestData\home_feed_demo_cleanup.sql

    Čísla z číselné řady příjmů (PR-...) se nevrací, nová budou pokračovat dál - to je
    správně, čísla dokladů se nikdy nepoužívají dvakrát.
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

DELETE a FROM dbo.Item_Application_Entry a
JOIN dbo.Item_Ledger_Entry i ON i.Entry_No IN (a.Inbound_Entry_No, a.Outbound_Entry_No)
WHERE i.Receipt_No IN (SELECT Receipt_No FROM dbo.Purchase_Receipt_Header WHERE Order_No LIKE 'TEST-%');

DELETE FROM dbo.Item_Ledger_Entry
WHERE Receipt_No IN (SELECT Receipt_No FROM dbo.Purchase_Receipt_Header WHERE Order_No LIKE 'TEST-%');

DELETE FROM dbo.Purchase_Receipt_Line
WHERE Receipt_No IN (SELECT Receipt_No FROM dbo.Purchase_Receipt_Header WHERE Order_No LIKE 'TEST-%');

DELETE FROM dbo.Purchase_Receipt_Header WHERE Order_No LIKE 'TEST-%';

DELETE FROM dbo.Purchase_Line WHERE Document_No LIKE 'TEST-%';
DELETE FROM dbo.Purchase_Header WHERE No_ LIKE 'TEST-%';
DELETE FROM dbo.Sales_Invoice_Line WHERE Document_No LIKE 'TEST-%';
DELETE FROM dbo.Sales_Invoice_Header WHERE Document_No LIKE 'TEST-%';
DELETE FROM dbo.Item WHERE Code = 'TESTPART2';

COMMIT TRANSACTION;
GO

SELECT 'zbyva_po' AS Co, COUNT(*) AS Pocet FROM dbo.Purchase_Header WHERE No_ LIKE 'TEST-%'
UNION ALL SELECT 'zbyva_so', COUNT(*) FROM dbo.Sales_Invoice_Header WHERE Document_No LIKE 'TEST-%'
UNION ALL SELECT 'zbyva_prijem', COUNT(*) FROM dbo.Purchase_Receipt_Header WHERE Order_No LIKE 'TEST-%'
UNION ALL SELECT 'zbyva_dil', COUNT(*) FROM dbo.Item WHERE Code = 'TESTPART2';
GO
