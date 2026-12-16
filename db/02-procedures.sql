USE Billing;
GO

CREATE OR ALTER PROCEDURE dbo.usp_Invoice_GetById
    @InvoiceId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT i.InvoiceId, i.Number, i.CustomerId, c.Name AS CustomerName, i.Status, i.IssuedOn, i.DueOn,
           i.TaxRate, i.Subtotal, i.Tax, i.Total, i.CreatedAt, i.PaidAt
    FROM dbo.Invoices i
    INNER JOIN dbo.Customers c ON c.CustomerId = i.CustomerId
    WHERE i.InvoiceId = @InvoiceId;

    SELECT l.[LineNo], l.Description, l.Quantity, l.UnitPrice, l.LineTotal
    FROM dbo.InvoiceLines l
    WHERE l.InvoiceId = @InvoiceId
    ORDER BY l.[LineNo];
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Invoice_List
    @CustomerId INT = NULL,
    @Status     CHAR(1) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (500) i.InvoiceId, i.Number, i.CustomerId, c.Name AS CustomerName, i.Status, i.IssuedOn, i.DueOn, i.Total
    FROM dbo.Invoices i
    INNER JOIN dbo.Customers c ON c.CustomerId = i.CustomerId
    WHERE (@CustomerId IS NULL OR i.CustomerId = @CustomerId)
      AND (@Status IS NULL OR i.Status = @Status)
    ORDER BY i.InvoiceId DESC;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Invoice_Insert
    @CustomerId INT,
    @IssuedOn   DATE,
    @DueDays    INT,
    @InvoiceId  INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @TaxRate DECIMAL(5, 2);
    SELECT @TaxRate = TaxRatePercent FROM dbo.Customers WHERE CustomerId = @CustomerId;

    DECLARE @Sequence INT = NEXT VALUE FOR dbo.InvoiceNumberSeq;
    DECLARE @Number VARCHAR(20) = 'INV-' + FORMAT(@Sequence, '000000');

    INSERT INTO dbo.Invoices (Number, CustomerId, Status, IssuedOn, DueOn, TaxRate)
    VALUES (@Number, @CustomerId, 'O', @IssuedOn, DATEADD(DAY, @DueDays, @IssuedOn), @TaxRate);

    SET @InvoiceId = SCOPE_IDENTITY();
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Invoice_RecalculateTotals
    @InvoiceId INT
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Subtotal DECIMAL(18, 2);
    SELECT @Subtotal = ISNULL(SUM(LineTotal), 0) FROM dbo.InvoiceLines WHERE InvoiceId = @InvoiceId;

    UPDATE dbo.Invoices
    SET Subtotal = @Subtotal,
        Tax      = ROUND(@Subtotal * TaxRate / 100, 2),
        Total    = @Subtotal + ROUND(@Subtotal * TaxRate / 100, 2)
    WHERE InvoiceId = @InvoiceId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Invoice_Pay
    @InvoiceId INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Invoices
    SET Status = 'P', PaidAt = SYSUTCDATETIME()
    WHERE InvoiceId = @InvoiceId AND Status = 'O';

    SELECT @@ROWCOUNT AS Affected;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Invoice_Cancel
    @InvoiceId INT
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.Invoices
    SET Status = 'C'
    WHERE InvoiceId = @InvoiceId AND Status = 'O';

    SELECT @@ROWCOUNT AS Affected;
END
GO
