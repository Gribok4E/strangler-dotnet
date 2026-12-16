using System.Globalization;
using Invoices.Service.Invoices;

namespace Strangler.UnitTests;

public class InvoiceCalculatorTests
{
    [Theory]
    [InlineData(2, "149.50", "299.00")]
    [InlineData(10000, "1000000", "10000000000")]
    [InlineData(3, "0", "0")]
    public void Line_total_is_quantity_times_price(int quantity, string unitPrice, string expected)
    {
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), InvoiceCalculator.LineTotal(quantity, decimal.Parse(unitPrice, CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("0.25", "10", "0.03")]
    [InlineData("0.35", "10", "0.04")]
    [InlineData("0.45", "10", "0.05")]
    [InlineData("1.00", "2.5", "0.03")]
    [InlineData("3.00", "7.5", "0.23")]
    [InlineData("348.00", "20", "69.60")]
    [InlineData("100.00", "0", "0")]
    [InlineData("0.01", "100", "0.01")]
    public void Tax_is_rounded_half_away_from_zero_like_sql_server(string subtotal, string taxRate, string expectedTax)
    {
        var totals = InvoiceCalculator.Totals([decimal.Parse(subtotal, CultureInfo.InvariantCulture)], decimal.Parse(taxRate, CultureInfo.InvariantCulture));

        Assert.Equal(decimal.Parse(expectedTax, CultureInfo.InvariantCulture), totals.Tax);
        Assert.Equal(decimal.Parse(subtotal, CultureInfo.InvariantCulture) + decimal.Parse(expectedTax, CultureInfo.InvariantCulture), totals.Total);
    }

    [Fact]
    public void Subtotal_is_the_sum_of_the_lines()
    {
        var totals = InvoiceCalculator.Totals([299.00m, 49.00m], 20m);

        Assert.Equal(new InvoiceTotals(348.00m, 69.60m, 417.60m), totals);
    }

    [Theory]
    [InlineData(1, "INV-000001")]
    [InlineData(123456, "INV-123456")]
    [InlineData(1234567, "INV-1234567")]
    public void Number_is_padded_to_six_digits(int sequence, string expected)
    {
        Assert.Equal(expected, InvoiceCalculator.Number(sequence));
    }
}
