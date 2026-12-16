namespace Invoices.Service.Invoices;

/// <summary>Input limits of the invoice API. They repeat the limits of the legacy application.</summary>
public static class InvoiceLimits
{
    public const int MaxLines = 100;
    public const int MaxDescriptionLength = 200;
    public const int MaxQuantity = 10_000;
    public const decimal MaxUnitPrice = 1_000_000m;
    public const int MaxDueDays = 365;
    public const int DefaultDueDays = 30;
    public const int MaxListRows = 500;
}
