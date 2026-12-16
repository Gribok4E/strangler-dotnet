namespace Invoices.Service.Invoices;

public readonly record struct InvoiceTotals(decimal Subtotal, decimal Tax, decimal Total);

/// <summary>Invoice arithmetic. It replaces the stored procedure <c>usp_Invoice_RecalculateTotals</c>.</summary>
public static class InvoiceCalculator
{
    public static decimal LineTotal(int quantity, decimal unitPrice)
    {
        return quantity * unitPrice;
    }

    /// <summary>Sums the lines and adds the tax.</summary>
    /// <remarks>Tax is rounded half away from zero, like <c>ROUND</c> in SQL Server. The default of <see cref="Math.Round(decimal, int)"/> gives other results.</remarks>
    public static InvoiceTotals Totals(IEnumerable<decimal> lineTotals, decimal taxRatePercent)
    {
        var subtotal = lineTotals.Sum();
        var tax = Math.Round(subtotal * taxRatePercent / 100m, 2, MidpointRounding.AwayFromZero);
        return new InvoiceTotals(subtotal, tax, subtotal + tax);
    }

    public static string Number(int sequence)
    {
        return FormattableString.Invariant($"INV-{sequence:000000}");
    }
}
