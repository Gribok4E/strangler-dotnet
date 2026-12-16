using System.Globalization;
using Invoices.Service.Data;

namespace Invoices.Service.Invoices;

public static class InvoiceEndpoints
{
    public static IEndpointRouteBuilder MapInvoiceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/invoices");
        group.MapGet("", ListAsync);
        group.MapGet("{id:int}", GetAsync);
        group.MapPost("", CreateAsync);
        group.MapPost("{id:int}/pay", PayAsync);
        group.MapPost("{id:int}/cancel", CancelAsync);
        return app;
    }

    private static async Task<IResult> ListAsync(HttpRequest request, InvoiceService service, CancellationToken cancellationToken)
    {
        var customerId = request.Query["customerId"].FirstOrDefault();
        var status = request.Query["status"].FirstOrDefault();
        var errors = new Dictionary<string, string[]>();

        int? customerFilter = null;
        if (!string.IsNullOrEmpty(customerId))
        {
            if (int.TryParse(customerId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
            {
                customerFilter = parsed;
            }
            else
            {
                errors["customerId"] = ["Customer id must be a positive whole number."];
            }
        }

        InvoiceStatus? statusFilter = null;
        if (!string.IsNullOrEmpty(status))
        {
            statusFilter = InvoiceStatusCodes.FromName(status);
            if (statusFilter is null)
            {
                errors["status"] = ["Status must be Open, Paid or Cancelled."];
            }
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        return Results.Ok(await service.ListAsync(new ListFilter(customerFilter, statusFilter), cancellationToken));
    }

    private static async Task<IResult> GetAsync(int id, InvoiceService service, CancellationToken cancellationToken)
    {
        var invoice = await service.GetAsync(id, cancellationToken);
        return invoice is null ? NotFound() : Results.Ok(invoice);
    }

    private static async Task<IResult> CreateAsync(CreateInvoiceRequest request, InvoiceService service, CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(request, cancellationToken);
        return result.Invoice is null
            ? Results.ValidationProblem(result.Errors)
            : Results.Created($"/api/invoices/{result.Invoice.Id}", result.Invoice);
    }

    private static async Task<IResult> PayAsync(int id, InvoiceService service, CancellationToken cancellationToken)
    {
        return ToResult(await service.PayAsync(id, cancellationToken), "Only an open invoice can be paid.");
    }

    private static async Task<IResult> CancelAsync(int id, InvoiceService service, CancellationToken cancellationToken)
    {
        return ToResult(await service.CancelAsync(id, cancellationToken), "Only an open invoice can be cancelled.");
    }

    private static IResult ToResult(StatusChangeResult result, string conflictDetail)
    {
        return result.Outcome switch
        {
            StatusChangeOutcome.NotFound => NotFound(),
            StatusChangeOutcome.Conflict => Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Invoice is not open", detail: conflictDetail),
            _ => Results.Ok(result.Invoice),
        };
    }

    private static IResult NotFound()
    {
        return Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Invoice not found");
    }
}
