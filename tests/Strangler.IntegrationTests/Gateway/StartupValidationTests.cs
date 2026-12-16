using Microsoft.Extensions.Options;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Gateway;

public class StartupValidationTests : GatewayTestBase
{
    [Theory]
    [InlineData("Strangler:Routes:invoices-read:NewPercent", "101", "NewPercent must be between 0 and 100")]
    [InlineData("Strangler:Routes:invoices-read:NewCluster", "nowhere", "does not match a cluster")]
    [InlineData("Strangler:Routes:invoices-read:NewCluster", "", "NewCluster is required")]
    [InlineData("Strangler:Routes:no-such-route:Mode", "Legacy", "does not match a route")]
    [InlineData("Strangler:Routes:invoices-read:Percent", "5", "Percent is not a known setting")]
    [InlineData("Strangler:StickyHeader", "", "StickyHeader must not be empty")]
    public void A_switch_that_is_not_valid_stops_the_start(string key, string value, string expectedError)
    {
        var gateway = Gateway().WithRoute(GatewayApp.ReadRoute, "New").With(key, value);

        var exception = Assert.Throws<InvalidOperationException>(() => gateway.CreateClient());

        Assert.Contains(expectedError, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Shadow:QueueCapacity", "0")]
    [InlineData("Shadow:Concurrency", "33")]
    [InlineData("Shadow:TimeoutSeconds", "0")]
    [InlineData("Shadow:MaxBodyBytes", "10")]
    public void A_shadow_limit_that_is_not_valid_stops_the_start(string key, string value)
    {
        var gateway = Gateway().With(key, value);

        var exception = Assert.Throws<OptionsValidationException>(() => gateway.CreateClient());

        Assert.Contains(key.Split(':')[1], exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_shadow_queue_that_could_hold_too_much_memory_stops_the_start()
    {
        var gateway = Gateway().With("Shadow:QueueCapacity", "1000").With("Shadow:MaxBodyBytes", "1048576");

        var exception = Assert.Throws<OptionsValidationException>(() => gateway.CreateClient());

        Assert.Contains("Shadow:QueueCapacity times Shadow:MaxBodyBytes", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_switch_file_that_cannot_be_read_stops_the_start()
    {
        var directory = Directory.CreateTempSubdirectory("strangler-switch-");
        try
        {
            var file = Path.Combine(directory.FullName, "strangler.json");
            await File.WriteAllTextAsync(file, "{ this is not json", TestContext.Current.CancellationToken);
            var gateway = Gateway().With("Strangler:SwitchFile", file);

            var exception = Assert.Throws<InvalidOperationException>(() => gateway.CreateClient());

            Assert.Contains("The switch file could not be read", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_missing_switch_file_starts_with_every_route_on_legacy()
    {
        var gateway = Gateway().With("Strangler:SwitchFile", Path.Combine(Path.GetTempPath(), "strangler-missing-" + Guid.NewGuid().ToString("N"), "strangler.json"));
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);

        Assert.Equal("legacy", response.Headers.GetValues(ServedBy).Single());
    }
}
