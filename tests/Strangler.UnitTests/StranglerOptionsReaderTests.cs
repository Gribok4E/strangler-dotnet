using Gateway.Routing;
using Microsoft.Extensions.Configuration;

namespace Strangler.UnitTests;

public class StranglerOptionsReaderTests
{
    [Fact]
    public void Reads_every_switch()
    {
        var errors = new List<string>();

        var options = StranglerOptionsReader.Read(
            Section(
                ("StickyHeader", "X-Tenant"),
                ("Routes:invoices-read:Mode", "shadow"),
                ("Routes:invoices-read:NewCluster", "invoices"),
                ("Routes:invoices-write:Mode", "New"),
                ("Routes:invoices-write:NewPercent", "25"),
                ("Routes:invoices-write:NewCluster", "invoices")),
            errors);

        Assert.Empty(errors);
        Assert.Equal("X-Tenant", options.StickyHeader);
        Assert.Equal(RouteMode.Shadow, options.Routes["invoices-read"].Mode);
        Assert.Equal(100, options.Routes["invoices-read"].NewPercent);
        Assert.Equal(RouteMode.New, options.Routes["INVOICES-WRITE"].Mode);
        Assert.Equal(25, options.Routes["invoices-write"].NewPercent);
        Assert.Equal("invoices", options.Routes["invoices-write"].NewCluster);
    }

    [Theory]
    [InlineData("""{"Routes":{"invoices-read":{"NewPercent":{}}}}""", "Routes:invoices-read:NewPercent")]
    [InlineData("""{"Routes":{"invoices-read":{"Mode":{}}}}""", "Routes:invoices-read:Mode")]
    [InlineData("""{"Routes":{"invoices-read":{"NewCluster":{}}}}""", "Routes:invoices-read:NewCluster")]
    [InlineData("""{"StickyHeader":{}}""", "StickyHeader")]
    public void A_leaf_without_a_value_is_an_error(string json, string key)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        var section = new ConfigurationBuilder().AddJsonStream(stream).Build();
        var errors = new List<string>();

        StranglerOptionsReader.Read(section, errors);

        Assert.Equal([$"Strangler:{key} must have a value."], errors);
    }

    [Fact]
    public void An_empty_routes_object_is_valid()
    {
        using var stream = new MemoryStream("""{"Routes":{}}"""u8.ToArray());
        var section = new ConfigurationBuilder().AddJsonStream(stream).Build();
        var errors = new List<string>();

        var options = StranglerOptionsReader.Read(section, errors);

        Assert.Empty(errors);
        Assert.Empty(options.Routes);
    }

    [Fact]
    public void A_route_with_no_values_is_legacy()
    {
        var errors = new List<string>();

        var options = StranglerOptionsReader.Read(Section(("Routes:invoices-read:NewCluster", "invoices")), errors);

        Assert.Empty(errors);
        Assert.Equal(RouteMode.Legacy, options.Routes["invoices-read"].Mode);
        Assert.Equal("X-Client-Id", options.StickyHeader);
    }

    [Theory]
    [InlineData("Mode", "Sideways")]
    [InlineData("Mode", "")]
    [InlineData("Mode", "1")]
    [InlineData("Mode", "New,Shadow")]
    [InlineData("Mode", "Legacy,New")]
    [InlineData("Mode", " New")]
    [InlineData("NewPercent", "1O")]
    [InlineData("NewPercent", "")]
    [InlineData("NewPercent", "-5")]
    [InlineData("NewPercent", "50.5")]
    [InlineData("NewPercent", " 50")]
    public void A_value_that_cannot_be_read_is_an_error_and_never_a_default(string key, string value)
    {
        var errors = new List<string>();

        StranglerOptionsReader.Read(Section(($"Routes:invoices-read:{key}", value)), errors);

        var error = Assert.Single(errors);
        Assert.StartsWith($"Strangler:Routes:invoices-read:{key} '{value}'", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Routes:invoices-read:NewPercnt", "Strangler:Routes:invoices-read:NewPercnt is not a known setting.")]
    [InlineData("Routes:invoices-read:Mod", "Strangler:Routes:invoices-read:Mod is not a known setting.")]
    [InlineData("Route:invoices-read:Mode", "Strangler:Route is not a known setting.")]
    public void A_key_with_a_typo_is_an_error(string key, string expected)
    {
        var errors = new List<string>();

        StranglerOptionsReader.Read(Section((key, "New"), ("SwitchFile", "x.json"), ("stickyheader", "X-Client-Id")), errors);

        Assert.Equal([expected], errors);
    }

    private static IConfiguration Section(params (string Key, string Value)[] values)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();
    }
}
