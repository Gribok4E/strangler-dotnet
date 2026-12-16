using Invoices.Service.Data;
using Microsoft.EntityFrameworkCore;

namespace Invoices.Service.Invoices;

public enum StatusChangeOutcome
{
    Changed,
    NotFound,
    Conflict,
}

public sealed record ListFilter(int? CustomerId, InvoiceStatus? Status);

public sealed record CreateResult(InvoiceResponse? Invoice, Dictionary<string, string[]> Errors);

public sealed record StatusChangeResult(StatusChangeOutcome Outcome, InvoiceResponse? Invoice);

/// <summary>Invoice use cases on the shared database. It replaces the invoice stored procedures of the legacy application.</summary>
public sealed class InvoiceService(BillingDbContext db, TimeProvider clock)
{
    public async Task<IReadOnlyList<InvoiceSummaryResponse>> ListAsync(ListFilter filter, CancellationToken cancellationToken)
    {
        var query = db.Invoices.AsNoTracking();
        if (filter.CustomerId is { } customerId)
        {
            query = query.Where(i => i.CustomerId == customerId);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(i => i.Status == status);
        }

        return await query
            .OrderByDescending(i => i.Id)
            .Take(InvoiceLimits.MaxListRows)
            .Select(i => new InvoiceSummaryResponse(i.Id, i.Number, i.CustomerId, i.Customer!.Name, i.Status, i.IssuedOn, i.DueOn, i.Total))
            .ToListAsync(cancellationToken);
    }

    public async Task<InvoiceResponse?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Customer)
            .Include(i => i.Lines.OrderBy(l => l.LineNo))
            .AsSplitQuery()
            .SingleOrDefaultAsync(i => i.Id == id, cancellationToken);

        return invoice is null ? null : ToResponse(invoice);
    }

    /// <summary>Creates an invoice. Returns field errors when the request is not valid or the customer does not exist.</summary>
    public async Task<CreateResult> CreateAsync(CreateInvoiceRequest request, CancellationToken cancellationToken)
    {
        var errors = CreateInvoiceValidator.Validate(request);
        if (errors.Count > 0)
        {
            return new CreateResult(null, errors);
        }

        var customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken);
        if (customer is null)
        {
            errors["customerId"] = ["Customer does not exist."];
            return new CreateResult(null, errors);
        }

        var issuedOn = request.IssuedOn ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var dueDays = request.DueDays ?? InvoiceLimits.DefaultDueDays;
        if (issuedOn.DayNumber + dueDays > DateOnly.MaxValue.DayNumber)
        {
            errors["issuedOn"] = ["Issue date plus due days is after the last supported date."];
            return new CreateResult(null, errors);
        }

        var lines = request.Lines!
            .Select((line, index) => new InvoiceLine
            {
                LineNo = index + 1,
                Description = line!.Description!.Trim(),
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                LineTotal = InvoiceCalculator.LineTotal(line.Quantity, line.UnitPrice),
            })
            .ToList();
        var totals = InvoiceCalculator.Totals(lines.Select(l => l.LineTotal), customer.TaxRatePercent);

        var sequence = await db.Database
            .SqlQuery<int>($"SELECT NEXT VALUE FOR dbo.InvoiceNumberSeq AS Value")
            .ToListAsync(cancellationToken);

        var invoice = new Invoice
        {
            Number = InvoiceCalculator.Number(sequence.Single()),
            CustomerId = customer.Id,
            Status = InvoiceStatus.Open,
            IssuedOn = issuedOn,
            DueOn = issuedOn.AddDays(dueDays),
            TaxRate = customer.TaxRatePercent,
            Subtotal = totals.Subtotal,
            Tax = totals.Tax,
            Total = totals.Total,
            Lines = lines,
        };

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();

        return new CreateResult(await GetAsync(invoice.Id, cancellationToken), errors);
    }

    public Task<StatusChangeResult> PayAsync(int id, CancellationToken cancellationToken)
    {
        return ChangeStatusAsync(
            id,
            query => query.ExecuteUpdateAsync(
                update => update.SetProperty(i => i.Status, InvoiceStatus.Paid).SetProperty(i => i.PaidAt, i => DateTime.UtcNow),
                cancellationToken),
            cancellationToken);
    }

    public Task<StatusChangeResult> CancelAsync(int id, CancellationToken cancellationToken)
    {
        return ChangeStatusAsync(
            id,
            query => query.ExecuteUpdateAsync(update => update.SetProperty(i => i.Status, InvoiceStatus.Cancelled), cancellationToken),
            cancellationToken);
    }

    private async Task<StatusChangeResult> ChangeStatusAsync(
        int id,
        Func<IQueryable<Invoice>, Task<int>> update,
        CancellationToken cancellationToken)
    {
        var affected = await update(db.Invoices.Where(i => i.Id == id && i.Status == InvoiceStatus.Open));
        var invoice = await GetAsync(id, cancellationToken);
        if (invoice is null)
        {
            return new StatusChangeResult(StatusChangeOutcome.NotFound, null);
        }

        return new StatusChangeResult(affected == 0 ? StatusChangeOutcome.Conflict : StatusChangeOutcome.Changed, invoice);
    }

    private static InvoiceResponse ToResponse(Invoice invoice)
    {
        return new InvoiceResponse(
            invoice.Id,
            invoice.Number,
            invoice.CustomerId,
            invoice.Customer!.Name,
            invoice.Status,
            invoice.IssuedOn,
            invoice.DueOn,
            invoice.TaxRate,
            invoice.Subtotal,
            invoice.Tax,
            invoice.Total,
            invoice.CreatedAt,
            invoice.PaidAt,
            [.. invoice.Lines.Select(l => new InvoiceLineResponse(l.LineNo, l.Description, l.Quantity, l.UnitPrice, l.LineTotal))]);
    }
}
