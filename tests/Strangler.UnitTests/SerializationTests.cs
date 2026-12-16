using System.Text.Json;
using Invoices.Service.Data;
using Invoices.Service.Infrastructure;

namespace Strangler.UnitTests;

public class SerializationTests
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new UtcDateTimeConverter() } };

    [Fact]
    public void Times_are_written_in_the_legacy_format()
    {
        var json = JsonSerializer.Serialize(new DateTime(2026, 2, 10, 9, 30, 0, DateTimeKind.Unspecified), Options);

        Assert.Equal("\"2026-02-10T09:30:00Z\"", json);
    }

    [Fact]
    public void Times_are_read_back_as_utc()
    {
        var value = JsonSerializer.Deserialize<DateTime>("\"2026-02-10T09:30:00Z\"", Options);

        Assert.Equal(new DateTime(2026, 2, 10, 9, 30, 0, DateTimeKind.Utc), value);
        Assert.Equal(DateTimeKind.Utc, value.Kind);
    }

    [Theory]
    [InlineData(InvoiceStatus.Open, "O")]
    [InlineData(InvoiceStatus.Paid, "P")]
    [InlineData(InvoiceStatus.Cancelled, "C")]
    public void Status_maps_to_the_legacy_code_and_back(InvoiceStatus status, string code)
    {
        Assert.Equal(code, InvoiceStatusCodes.ToCode(status));
        Assert.Equal(status, InvoiceStatusCodes.FromCode(code));
    }

    [Theory]
    [InlineData("open", InvoiceStatus.Open)]
    [InlineData(" PAID ", InvoiceStatus.Paid)]
    [InlineData("Cancelled", InvoiceStatus.Cancelled)]
    [InlineData("Open,Cancelled", null)]
    [InlineData("2", null)]
    [InlineData("", null)]
    public void Status_names_are_matched_exactly(string name, InvoiceStatus? expected)
    {
        Assert.Equal(expected, InvoiceStatusCodes.FromName(name));
    }

    [Fact]
    public void Unknown_status_code_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InvoiceStatusCodes.FromCode("X"));
        Assert.Throws<ArgumentOutOfRangeException>(() => InvoiceStatusCodes.ToCode((InvoiceStatus)9));
    }
}
