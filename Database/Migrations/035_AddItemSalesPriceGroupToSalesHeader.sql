USE [CARDIS_test];
GO

/*  Cenová skupina (Item_Sales_Price_Group), podle které je doklad naceněn.

    Dřív se při každém zobrazení/přidání řádku dotazovala přímo na zákazníka
    (Sell-to) - teď se bere od plátce (Bill-to) a ukládá se na hlavičku, stejně
    jako Purch_Order_Type: změna zákazníka mění i plátce (to uz delal
    ApplyToSalesHeaderAsync), a se změnou plátce - ať už přišla se zákazníkem,
    nebo sama - se podle tohoto sloupce přeceňují řádky typu Item. Beze změny
    zůstává to, co uz je vyúčtováno/vyskladněno.
*/

IF COL_LENGTH('Sales_Invoice_Header', 'Item_Sales_Price_Group') IS NULL
BEGIN
    ALTER TABLE Sales_Invoice_Header ADD Item_Sales_Price_Group nvarchar(10) NULL;
    PRINT 'Sales_Invoice_Header.Item_Sales_Price_Group pridan';
END
ELSE PRINT 'Sales_Invoice_Header.Item_Sales_Price_Group uz existuje';
GO

IF COL_LENGTH('Posted_Sales_Invoice_Header', 'Item_Sales_Price_Group') IS NULL
BEGIN
    ALTER TABLE Posted_Sales_Invoice_Header ADD Item_Sales_Price_Group nvarchar(10) NULL;
    PRINT 'Posted_Sales_Invoice_Header.Item_Sales_Price_Group pridan';
END
ELSE PRINT 'Posted_Sales_Invoice_Header.Item_Sales_Price_Group uz existuje';
GO

/*  Rozepsané doklady, které sloupec ještě nemají vyplněný: doplnit od plátce
    (nebo od zákazníka, kde plátce chybí) - stejné pravidlo, jaké teď drží
    ApplyHeaderEditsAsync při každé další změně. */
UPDATE h
SET h.Item_Sales_Price_Group = c.ItemSalesPriceGroup
FROM Sales_Invoice_Header h
INNER JOIN Customer c
    ON c.CustomerNo = COALESCE(h.Bill_to_Customer_No, h.Customer_No)
WHERE h.Item_Sales_Price_Group IS NULL
    AND COALESCE(h.Bill_to_Customer_No, h.Customer_No) IS NOT NULL;
PRINT CONCAT('Sales_Invoice_Header.Item_Sales_Price_Group doplnen u ', @@ROWCOUNT, ' hlavicek');
GO

UPDATE p
SET p.Item_Sales_Price_Group = c.ItemSalesPriceGroup
FROM Posted_Sales_Invoice_Header p
INNER JOIN Customer c
    ON c.CustomerNo = COALESCE(p.Bill_to_Customer_No, p.Customer_No)
WHERE p.Item_Sales_Price_Group IS NULL
    AND COALESCE(p.Bill_to_Customer_No, p.Customer_No) IS NOT NULL;
PRINT CONCAT('Posted_Sales_Invoice_Header.Item_Sales_Price_Group doplnen u ', @@ROWCOUNT, ' hlavicek');
GO
