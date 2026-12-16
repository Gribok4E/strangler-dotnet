USE Billing;
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Customers)
BEGIN
    INSERT INTO dbo.Customers (Name, Email, TaxRatePercent)
    VALUES (N'Northwind Bikes', N'billing@northwind-bikes.example', 20.00),
           (N'Harbor Coffee Roasters', N'accounts@harbor-coffee.example', 7.50),
           (N'Pine Street Dental', N'office@pine-street-dental.example', 0.00);

    DECLARE @InvoiceId INT;

    EXEC dbo.usp_Invoice_Insert @CustomerId = 1, @IssuedOn = '2026-01-15', @DueDays = 30, @InvoiceId = @InvoiceId OUTPUT;
    INSERT INTO dbo.InvoiceLines (InvoiceId, [LineNo], Description, Quantity, UnitPrice, LineTotal)
    VALUES (@InvoiceId, 1, N'Workshop service plan', 2, 149.50, 299.00),
           (@InvoiceId, 2, N'Brake pads', 4, 12.25, 49.00);
    EXEC dbo.usp_Invoice_RecalculateTotals @InvoiceId = @InvoiceId;

    EXEC dbo.usp_Invoice_Insert @CustomerId = 2, @IssuedOn = '2026-02-01', @DueDays = 14, @InvoiceId = @InvoiceId OUTPUT;
    INSERT INTO dbo.InvoiceLines (InvoiceId, [LineNo], Description, Quantity, UnitPrice, LineTotal)
    VALUES (@InvoiceId, 1, N'Espresso machine rental', 1, 85.00, 85.00);
    EXEC dbo.usp_Invoice_RecalculateTotals @InvoiceId = @InvoiceId;
    UPDATE dbo.Invoices SET Status = 'P', PaidAt = '2026-02-10T09:30:00' WHERE InvoiceId = @InvoiceId;

    EXEC dbo.usp_Invoice_Insert @CustomerId = 3, @IssuedOn = '2026-02-20', @DueDays = 30, @InvoiceId = @InvoiceId OUTPUT;
    INSERT INTO dbo.InvoiceLines (InvoiceId, [LineNo], Description, Quantity, UnitPrice, LineTotal)
    VALUES (@InvoiceId, 1, N'Sterilization supplies', 10, 3.35, 33.50);
    EXEC dbo.usp_Invoice_RecalculateTotals @InvoiceId = @InvoiceId;
    UPDATE dbo.Invoices SET Status = 'C' WHERE InvoiceId = @InvoiceId;

    UPDATE dbo.Invoices SET CreatedAt = DATEADD(HOUR, 8, CAST(IssuedOn AS DATETIME2(0)));
    UPDATE dbo.Customers SET CreatedAt = '2026-01-02T08:00:00';
END
GO
