/*
    011_AddServiceDocuments.sql

    Adds the Service document family, built from the same template as the Sales one
    (Sales_Invoice_Header/Line + Posted_Sales_Invoice_Header/Line):

      - Service_Header / Service_Line            - the open documents (Quote, Order, Invoice,
                                                   Credit Memo), keyed by (Document_Type,
                                                   Document_No) exactly like the sales pair is
                                                   after 005.
      - Posted_Service_Header / Posted_Service_Line - what posting leaves behind, keyed by
                                                   Document_No like the posted sales pair.

    What a service document has beyond its sales counterpart is VIN: the vehicle being
    serviced, FK to Vehicle (VIN), on the header and carried through to the posted header.
    Service lines are parts (Item), work (Labor), Account and Comment - there is no Vehicle
    line type, because the vehicle belongs to the document, not to a line.

    Column types mirror the sales tables field for field, including the ones the sales tables
    only got later (009/010: Sell_to_Customer_Name, Document_Date, Due_Date, Location_Code,
    Payment_Terms_Code, Payment_Method_Code, Unit_of_Measure, Amount_Including_VAT), so the
    two families stay comparable. FKs follow the sales tables as well: General_group,
    VAT_group, Product_group and line -> header, plus VIN -> Vehicle. Customer_No, Location
    and the payment codes are left without FKs, the same way 009 added them on the sales side.

    Safe to re-run: every object is created only when missing.

    Needs No. Series set up for SERVICE_QUOTE / SERVICE_ORDER / SERVICE_INVOICE /
    SERVICE_CREDIT_MEMO in No. Series Setup before a service document can be created - the
    registers themselves come from NoSeriesRegisters in code, so they show up on the Setup
    page without any data change here.

    Run against the DB configured in appsettings.Development.json (ConnectionStrings:CardisDb).
*/

SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- ============================================================================
-- Service_Header - the open service document
-- ============================================================================

IF OBJECT_ID(N'dbo.Service_Header', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Service_Header
    (
        Document_Type         NVARCHAR(50) NOT NULL,
        Document_No           NVARCHAR(20) NOT NULL,
        Order_No              NVARCHAR(20) NULL,
        Quote_No              NVARCHAR(20) NULL,
        Posting_Date          DATE NULL,
        Document_Date         DATE NULL,
        Due_Date              DATE NULL,
        Customer_No           NVARCHAR(20) NULL,
        Sell_to_Customer_Name NVARCHAR(100) NULL,
        VIN                   NVARCHAR(20) NULL,
        General_Group_Code    NVARCHAR(10) NULL,
        VAT_Group_Code        NVARCHAR(10) NULL,
        Currency_Code         NVARCHAR(10) NULL,
        Payment_Terms_Code    NVARCHAR(10) NULL,
        Payment_Method_Code   NVARCHAR(10) NULL,
        Location_Code         NVARCHAR(20) NULL,
        Amount                DECIMAL(18, 2) NULL,
        Amount_Including_VAT  DECIMAL(18, 2) NULL,
        Status                NVARCHAR(20) NOT NULL DEFAULT 'Draft',
        CONSTRAINT PK_Service_Header PRIMARY KEY (Document_Type, Document_No),
        CONSTRAINT FK_ServiceHeader_Vehicle
            FOREIGN KEY (VIN) REFERENCES dbo.Vehicle (VIN),
        CONSTRAINT FK_ServiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code),
        CONSTRAINT FK_ServiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code)
    );
END;

-- ============================================================================
-- Service_Line
-- ============================================================================

IF OBJECT_ID(N'dbo.Service_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Service_Line
    (
        Document_Type        NVARCHAR(50) NOT NULL,
        Document_No          NVARCHAR(20) NOT NULL,
        Line_No              INT NOT NULL,
        Type                 NVARCHAR(20) NULL,
        No_                  NVARCHAR(20) NULL,
        Description          NVARCHAR(100) NULL,
        Unit_of_Measure      NVARCHAR(10) NULL,
        Location_Code        NVARCHAR(10) NULL,
        Quantity             DECIMAL(18, 2) NULL,
        Unit_Price           DECIMAL(18, 2) NULL,
        Product_Group_Code   NVARCHAR(20) NULL,
        Line_Amount          DECIMAL(18, 2) NULL,
        VAT_Percent          DECIMAL(5, 2) NULL,
        Amount_Including_VAT DECIMAL(18, 2) NULL,
        CONSTRAINT PK_Service_Line PRIMARY KEY (Document_Type, Document_No, Line_No),
        CONSTRAINT FK_ServiceLine_Header
            FOREIGN KEY (Document_Type, Document_No) REFERENCES dbo.Service_Header (Document_Type, Document_No),
        CONSTRAINT FK_ServiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code)
    );
END;

-- ============================================================================
-- Posted_Service_Header
-- ============================================================================

IF OBJECT_ID(N'dbo.Posted_Service_Header', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Posted_Service_Header
    (
        Document_No           NVARCHAR(20) NOT NULL PRIMARY KEY,
        Document_Type         NVARCHAR(50) NOT NULL,
        Posting_Date          DATE NULL,
        Document_Date         DATE NULL,
        Due_Date              DATE NULL,
        Customer_No           NVARCHAR(20) NULL,
        Sell_to_Customer_Name NVARCHAR(100) NULL,
        VIN                   NVARCHAR(20) NULL,
        General_Group_Code    NVARCHAR(10) NULL,
        VAT_Group_Code        NVARCHAR(10) NULL,
        Currency_Code         NVARCHAR(10) NULL,
        Amount                DECIMAL(18, 2) NULL,
        Amount_Including_VAT  DECIMAL(18, 2) NULL,
        Posted_At             DATETIME2 NOT NULL,
        Posted_By             NVARCHAR(50) NULL,
        CONSTRAINT FK_PostedServiceHeader_Vehicle
            FOREIGN KEY (VIN) REFERENCES dbo.Vehicle (VIN),
        CONSTRAINT FK_PostedServiceHeader_GeneralGroup
            FOREIGN KEY (General_Group_Code) REFERENCES dbo.General_group (Code),
        CONSTRAINT FK_PostedServiceHeader_VatGroup
            FOREIGN KEY (VAT_Group_Code) REFERENCES dbo.[VAT_group] (Code)
    );
END;

-- ============================================================================
-- Posted_Service_Line
-- ============================================================================

IF OBJECT_ID(N'dbo.Posted_Service_Line', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Posted_Service_Line
    (
        Document_No          NVARCHAR(20) NOT NULL,
        Line_No              INT NOT NULL,
        Type                 NVARCHAR(20) NULL,
        No_                  NVARCHAR(20) NULL,
        Description          NVARCHAR(100) NULL,
        Unit_of_Measure      NVARCHAR(10) NULL,
        Location_Code        NVARCHAR(10) NULL,
        Quantity             DECIMAL(18, 2) NULL,
        Unit_Price           DECIMAL(18, 2) NULL,
        Product_Group_Code   NVARCHAR(20) NULL,
        Line_Amount          DECIMAL(18, 2) NULL,
        VAT_Percent          DECIMAL(5, 2) NULL,
        Amount_Including_VAT DECIMAL(18, 2) NULL,
        CONSTRAINT PK_Posted_Service_Line PRIMARY KEY (Document_No, Line_No),
        CONSTRAINT FK_PostedServiceLine_Header
            FOREIGN KEY (Document_No) REFERENCES dbo.Posted_Service_Header (Document_No),
        CONSTRAINT FK_PostedServiceLine_ProductGroup
            FOREIGN KEY (Product_Group_Code) REFERENCES dbo.Product_group (Code)
    );
END;

COMMIT TRANSACTION;
