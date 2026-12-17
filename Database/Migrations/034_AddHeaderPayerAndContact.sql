USE [CARDIS_test];
GO

/*  Plátce, telefon a e-mail na prodejní hlavičce.

    Bill_to_Customer_No a Bill_to_Customer_Name na hlavičce už byly - doklad si je
    bral ze zákazníka a účtování je přenášelo na zaúčtovanou fakturu, jen je karta
    neukazovala. Přibývá sem tedy jen kontakt, a to jako vlastní sloupce dokladu:
    telefon a e-mail se na kartě zákazníka mění v čase a doklad má nést ten, který
    platil, když vznikl - stejně jako nese jméno a adresu.

    Delky podle Address, odkud se hodnoty berou: PhoneNo nvarchar(30), Email
    nvarchar(100).
*/

IF COL_LENGTH('Sales_Invoice_Header', 'Phone_No') IS NULL
BEGIN
    ALTER TABLE Sales_Invoice_Header ADD Phone_No nvarchar(30) NULL;
    PRINT 'Sales_Invoice_Header.Phone_No pridan';
END
ELSE PRINT 'Sales_Invoice_Header.Phone_No uz existuje';
GO

IF COL_LENGTH('Sales_Invoice_Header', 'E_Mail') IS NULL
BEGIN
    ALTER TABLE Sales_Invoice_Header ADD E_Mail nvarchar(100) NULL;
    PRINT 'Sales_Invoice_Header.E_Mail pridan';
END
ELSE PRINT 'Sales_Invoice_Header.E_Mail uz existuje';
GO

/*  Na zaúčtované faktuře taky: je to doklad, podle kterého se platí, a kontakt na
    plátce z něj nesmí zmizet jen proto, že se mezitím změnila karta. */
IF COL_LENGTH('Posted_Sales_Invoice_Header', 'Phone_No') IS NULL
BEGIN
    ALTER TABLE Posted_Sales_Invoice_Header ADD Phone_No nvarchar(30) NULL;
    PRINT 'Posted_Sales_Invoice_Header.Phone_No pridan';
END
ELSE PRINT 'Posted_Sales_Invoice_Header.Phone_No uz existuje';
GO

IF COL_LENGTH('Posted_Sales_Invoice_Header', 'E_Mail') IS NULL
BEGIN
    ALTER TABLE Posted_Sales_Invoice_Header ADD E_Mail nvarchar(100) NULL;
    PRINT 'Posted_Sales_Invoice_Header.E_Mail pridan';
END
ELSE PRINT 'Posted_Sales_Invoice_Header.E_Mail uz existuje';
GO

/*  Rozepsané doklady, které plátce ještě nemají (vznikly dřív, než ho hlavička
    plnila): doplnit zákazníkem, protože to je výchozí stav. */
UPDATE Sales_Invoice_Header
SET Bill_to_Customer_No = Customer_No,
    Bill_to_Customer_Name = Sell_to_Customer_Name
WHERE Bill_to_Customer_No IS NULL AND Customer_No IS NOT NULL;
PRINT CONCAT('Platce doplnen u ', @@ROWCOUNT, ' hlavicek');
GO
