USE [CARDIS_test];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/*
    document_defaults_test_seed.sql

    Gives the test customers and vendors something worth inheriting: posting groups,
    payment terms and methods, a currency, a salesperson. Without these the cards fill in
    nothing and there is no way to see whether they work.

    Also blocks one customer and one vendor, so "a blocked partner cannot be picked" has
    something to refuse.

    Idempotent: plain UPDATEs of named rows, run as often as you like. Nothing is deleted.

    Run from this directory:
        sqlcmd -S SQL2019 -E -f 65001 -i document_defaults_test_seed.sql
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

-- Domestic customer paying on 14 days, by transfer, with a salesperson of their own.
UPDATE dbo.Customer
SET GeneralGroupCode = 'TUZEMSKO',
    VATGroupCode = '21',
    CustomerPostingGroup = 'TUZEMSKO',
    PaymentTermsCode = '14DNI',
    PaymentMethodCode = 'BANK',
    CurrencyCode = 'CZK',
    SalespersonCode = 'JN'
WHERE CustomerNo = 'C00013';

-- Another one on different terms, so a swap between the two is visible.
UPDATE dbo.Customer
SET GeneralGroupCode = 'TUZEMSKO',
    VATGroupCode = '21',
    CustomerPostingGroup = 'TUZEMSKO',
    PaymentTermsCode = '30DNI',
    PaymentMethodCode = 'CASH',
    CurrencyCode = 'CZK',
    SalespersonCode = 'PK'
WHERE CustomerNo = 'C00012';

-- Outside the EU: a different general group means a different VAT rate on the lines.
UPDATE dbo.Customer
SET GeneralGroupCode = 'ZAHRANICI',
    VATGroupCode = '21',
    CustomerPostingGroup = 'TUZEMSKO',
    PaymentTermsCode = 'HOTOVE',
    PaymentMethodCode = 'CASH',
    CurrencyCode = 'EUR'
WHERE CustomerNo = 'C00015';

-- Blocked: must not be offered by the lookup and must be refused on the server.
UPDATE dbo.Customer
SET Blocked = 1
WHERE CustomerNo = 'C00011';

UPDATE dbo.Vendor
SET GeneralGroupCode = 'TUZEMSKO',
    VATGroupCode = '21',
    VendorPostingGroup = 'TUZEMSKO',
    PaymentTermsCode = '30DNI',
    PaymentMethodCode = 'BANK',
    CurrencyCode = 'CZK'
WHERE No_ = '10000';

UPDATE dbo.Vendor
SET Name = N'Blokovaný dodavatel s.r.o.',
    Blocked = 1
WHERE No_ = 'V0003';

UPDATE dbo.Vendor
SET Name = N'PartsEU dodávky s.r.o.',
    GeneralGroupCode = 'TUZEMSKO',
    VATGroupCode = '21',
    VendorPostingGroup = 'TUZEMSKO',
    PaymentTermsCode = '7DNI',
    PaymentMethodCode = 'BANK',
    CurrencyCode = 'CZK',
    Blocked = 0
WHERE No_ = 'V0002';
GO

SELECT CustomerNo, GeneralGroupCode, VATGroupCode, CustomerPostingGroup,
       PaymentTermsCode, PaymentMethodCode, CurrencyCode, SalespersonCode, Blocked
FROM dbo.Customer ORDER BY CustomerNo;

SELECT No_, Name, GeneralGroupCode, VendorPostingGroup, PaymentTermsCode,
       PaymentMethodCode, CurrencyCode, Blocked
FROM dbo.Vendor ORDER BY No_;
GO
