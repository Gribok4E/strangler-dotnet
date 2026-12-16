IF DB_ID(N'Billing') IS NULL
BEGIN
    CREATE DATABASE Billing;
END
GO

USE Billing;
GO

IF OBJECT_ID(N'dbo.Customers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Customers
    (
        CustomerId     INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Customers PRIMARY KEY,
        Name           NVARCHAR(100)      NOT NULL,
        Email          NVARCHAR(200)      NOT NULL,
        TaxRatePercent DECIMAL(5, 2)      NOT NULL CONSTRAINT DF_Customers_TaxRatePercent DEFAULT (0),
        CreatedAt      DATETIME2(0)       NOT NULL CONSTRAINT DF_Customers_CreatedAt DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT CK_Customers_TaxRatePercent CHECK (TaxRatePercent BETWEEN 0 AND 100)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.sequences WHERE name = N'InvoiceNumberSeq' AND schema_id = SCHEMA_ID(N'dbo'))
BEGIN
    CREATE SEQUENCE dbo.InvoiceNumberSeq AS INT START WITH 1 INCREMENT BY 1;
END
GO

IF OBJECT_ID(N'dbo.Invoices', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Invoices
    (
        InvoiceId  INT IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Invoices PRIMARY KEY,
        Number     VARCHAR(20)        NOT NULL CONSTRAINT UQ_Invoices_Number UNIQUE,
        CustomerId INT                NOT NULL CONSTRAINT FK_Invoices_Customers REFERENCES dbo.Customers (CustomerId),
        Status     CHAR(1)            NOT NULL CONSTRAINT DF_Invoices_Status DEFAULT ('O'),
        IssuedOn   DATE               NOT NULL,
        DueOn      DATE               NOT NULL,
        TaxRate    DECIMAL(5, 2)      NOT NULL,
        Subtotal   DECIMAL(18, 2)     NOT NULL CONSTRAINT DF_Invoices_Subtotal DEFAULT (0),
        Tax        DECIMAL(18, 2)     NOT NULL CONSTRAINT DF_Invoices_Tax DEFAULT (0),
        Total      DECIMAL(18, 2)     NOT NULL CONSTRAINT DF_Invoices_Total DEFAULT (0),
        CreatedAt  DATETIME2(0)       NOT NULL CONSTRAINT DF_Invoices_CreatedAt DEFAULT (SYSUTCDATETIME()),
        PaidAt     DATETIME2(0)       NULL,
        CONSTRAINT CK_Invoices_Status CHECK (Status IN ('O', 'P', 'C'))
    );

    CREATE INDEX IX_Invoices_CustomerId ON dbo.Invoices (CustomerId);
END
GO

IF OBJECT_ID(N'dbo.InvoiceLines', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.InvoiceLines
    (
        InvoiceId   INT            NOT NULL CONSTRAINT FK_InvoiceLines_Invoices REFERENCES dbo.Invoices (InvoiceId),
        [LineNo]    INT            NOT NULL,
        Description NVARCHAR(200)  NOT NULL,
        Quantity    INT            NOT NULL,
        UnitPrice   DECIMAL(18, 2) NOT NULL,
        LineTotal   DECIMAL(18, 2) NOT NULL,
        CONSTRAINT PK_InvoiceLines PRIMARY KEY (InvoiceId, [LineNo])
    );
END
GO
