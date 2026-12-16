namespace Invoices.Service.Data;

/// <summary>A customer row. The legacy application owns this table; the service only reads it.</summary>
public sealed class Customer
{
    public int Id { get; set; }

    public required string Name { get; set; }

    public decimal TaxRatePercent { get; set; }
}
