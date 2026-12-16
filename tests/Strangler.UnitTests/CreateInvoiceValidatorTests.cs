using System.Globalization;
using Invoices.Service.Invoices;

namespace Strangler.UnitTests;

public class CreateInvoiceValidatorTests
{
    private static readonly CreateInvoiceLineRequest ValidLine = new("Service", 1, 10.00m);

    [Fact]
    public void A_valid_request_has_no_errors()
    {
        Assert.Empty(CreateInvoiceValidator.Validate(new CreateInvoiceRequest(1, new DateOnly(2026, 3, 1), 30, [ValidLine])));
    }

    [Fact]
    public void The_largest_allowed_values_are_valid()
    {
        var line = new CreateInvoiceLineRequest(new string('x', InvoiceLimits.MaxDescriptionLength), InvoiceLimits.MaxQuantity, InvoiceLimits.MaxUnitPrice);
        var request = new CreateInvoiceRequest(1, null, InvoiceLimits.MaxDueDays, [.. Enumerable.Repeat(line, InvoiceLimits.MaxLines)]);

        Assert.Empty(CreateInvoiceValidator.Validate(request));
    }

    [Fact]
    public void Description_length_is_checked_after_trimming()
    {
        var line = ValidLine with { Description = "  " + new string('x', InvoiceLimits.MaxDescriptionLength) + "  " };

        Assert.Empty(CreateInvoiceValidator.Validate(new CreateInvoiceRequest(1, null, null, [line])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Customer_id_must_be_positive(int customerId)
    {
        Assert.Equal(["customerId"], CreateInvoiceValidator.Validate(new CreateInvoiceRequest(customerId, null, null, [ValidLine])).Keys);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(366)]
    public void Due_days_must_be_in_range(int dueDays)
    {
        Assert.Equal(["dueDays"], CreateInvoiceValidator.Validate(new CreateInvoiceRequest(1, null, dueDays, [ValidLine])).Keys);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(101)]
    public void Line_count_must_be_in_range(int count)
    {
        IReadOnlyList<CreateInvoiceLineRequest?>? lines = count < 0 ? null : [.. Enumerable.Repeat(ValidLine, count)];

        Assert.Equal(["lines"], CreateInvoiceValidator.Validate(new CreateInvoiceRequest(1, null, null, lines)).Keys);
    }

    [Fact]
    public void An_empty_line_is_named_by_its_index()
    {
        Assert.Equal(["lines[1]"], CreateInvoiceValidator.Validate(new CreateInvoiceRequest(1, null, null, [ValidLine, null])).Keys);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Description_is_required(string? description)
    {
        AssertLineError(ValidLine with { Description = description }, "lines[0].description");
    }

    [Fact]
    public void Description_over_the_limit_is_not_valid()
    {
        AssertLineError(ValidLine with { Description = new string('x', InvoiceLimits.MaxDescriptionLength + 1) }, "lines[0].description");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(10001)]
    public void Quantity_must_be_in_range(int quantity)
    {
        AssertLineError(ValidLine with { Quantity = quantity }, "lines[0].quantity");
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1000000.01")]
    [InlineData("1.234")]
    public void Unit_price_must_be_in_range_with_two_decimals(string unitPrice)
    {
        AssertLineError(ValidLine with { UnitPrice = decimal.Parse(unitPrice, CultureInfo.InvariantCulture) }, "lines[0].unitPrice");
    }

    [Fact]
    public void All_errors_are_returned_together()
    {
        var errors = CreateInvoiceValidator.Validate(new CreateInvoiceRequest(0, null, 999, [new CreateInvoiceLineRequest("", 0, -1m)]));

        Assert.Equal(["customerId", "dueDays", "lines[0].description", "lines[0].quantity", "lines[0].unitPrice"], errors.Keys.Order());
    }

    private static void AssertLineError(CreateInvoiceLineRequest line, string expectedKey)
    {
        Assert.Equal([expectedKey], CreateInvoiceValidator.Validate(new CreateInvoiceRequest(1, null, null, [line])).Keys);
    }
}
