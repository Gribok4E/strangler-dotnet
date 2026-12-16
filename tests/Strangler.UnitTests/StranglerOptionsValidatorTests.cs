using Gateway.Routing;

namespace Strangler.UnitTests;

public class StranglerOptionsValidatorTests
{
    private static readonly HashSet<string> RouteIds = ["invoices-read", "invoices-write"];
    private static readonly HashSet<string> ClusterIds = ["legacy", "invoices"];

    [Fact]
    public void No_switches_is_valid()
    {
        Assert.Empty(StranglerOptionsValidator.Validate(new StranglerOptions(), RouteIds, ClusterIds));
    }

    [Theory]
    [InlineData(RouteMode.Legacy, 100, "")]
    [InlineData(RouteMode.Legacy, 0, "invoices")]
    [InlineData(RouteMode.Shadow, 100, "invoices")]
    [InlineData(RouteMode.New, 0, "invoices")]
    [InlineData(RouteMode.New, 100, "invoices")]
    public void Valid_switches_pass(RouteMode mode, int percent, string cluster)
    {
        Assert.Empty(StranglerOptionsValidator.Validate(With("invoices-read", mode, percent, cluster), RouteIds, ClusterIds));
    }

    [Theory]
    [InlineData("unknown-route", RouteMode.New, 100, "invoices", "does not match a route")]
    [InlineData("invoices-read", RouteMode.New, -1, "invoices", "NewPercent must be between 0 and 100")]
    [InlineData("invoices-read", RouteMode.New, 101, "invoices", "NewPercent must be between 0 and 100")]
    [InlineData("invoices-read", RouteMode.New, 100, "", "NewCluster is required")]
    [InlineData("invoices-read", RouteMode.Shadow, 100, " ", "NewCluster is required")]
    [InlineData("invoices-read", RouteMode.Shadow, 100, "missing", "does not match a cluster")]
    [InlineData("invoices-read", RouteMode.Legacy, 100, "missing", "does not match a cluster")]
    public void Invalid_switches_are_named(string routeId, RouteMode mode, int percent, string cluster, string expected)
    {
        var errors = StranglerOptionsValidator.Validate(With(routeId, mode, percent, cluster), RouteIds, ClusterIds);

        Assert.Contains(errors, error => error.Contains(expected, StringComparison.Ordinal) && error.Contains(routeId, StringComparison.Ordinal));
    }

    [Fact]
    public void Empty_sticky_header_is_not_valid()
    {
        var errors = StranglerOptionsValidator.Validate(new StranglerOptions { StickyHeader = " " }, RouteIds, ClusterIds);

        Assert.Single(errors);
    }

    private static StranglerOptions With(string routeId, RouteMode mode, int percent, string cluster)
    {
        var options = new StranglerOptions();
        options.Routes[routeId] = new RouteSwitch { Mode = mode, NewPercent = percent, NewCluster = cluster };
        return options;
    }
}
