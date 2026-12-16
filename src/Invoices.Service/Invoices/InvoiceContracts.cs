using Invoices.Service.Data;

namespace Invoices.Service.Invoices;

public sealed record CreateInvoiceRequest(
    int CustomerId,
    DateOnly? IssuedOn,
    int? DueDays,
    IReadOnlyList<CreateInvoiceLineRequest?>? Lines);

public sealed record CreateInvoiceLineRequest(string? Description, int Quantity, decimal UnitPrice);

public sealed record InvoiceResponse(
    int Id,
    string Number,
    int CustomerId,
    string CustomerName,
    InvoiceStatus Status,
    DateOnly IssuedOn,
    DateOnly DueOn,
    decimal TaxRate,
    decimal Subtotal,
    decimal Tax,
    decimal Total,
    DateTime CreatedAt,
    DateTime? PaidAt,
    IReadOnlyList<InvoiceLineResponse> Lines);

public sealed record InvoiceLineResponse(int LineNo, string Description, int Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record InvoiceSummaryResponse(
    int Id,
    string Number,
    int CustomerId,
    string CustomerName,
    InvoiceStatus Status,
    DateOnly IssuedOn,
    DateOnly DueOn,
    decimal Total);
