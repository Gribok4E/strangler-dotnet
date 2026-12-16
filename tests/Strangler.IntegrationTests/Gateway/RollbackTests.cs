using Microsoft.Extensions.Logging;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Gateway;

public class RollbackTests : GatewayTestBase
{
    private const string ReadMode = "Strangler:Routes:invoices-read:Mode";
    private const string ReadPercent = "Strangler:Routes:invoices-read:NewPercent";

    [Fact]
    public async Task A_configuration_reload_moves_the_next_request_back_to_legacy_without_a_restart()
    {
        var gateway = Gateway().WithRoute(GatewayApp.ReadRoute, "New");
        using var client = gateway.CreateClient();

        var before = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        gateway.Reload((ReadMode, "Legacy"));
        var after = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);

        Assert.Equal("new", before.Headers.GetValues(ServedBy).Single());
        Assert.Equal("legacy", after.Headers.GetValues(ServedBy).Single());
        Assert.Contains(
            gateway.Logs.Lines,
            line => line.Level == LogLevel.Information && line.Message == "Route invoices-read switched from New 100% to Legacy");
    }

    [Fact]
    public async Task A_route_can_walk_through_every_mode_while_the_gateway_runs()
    {
        var gateway = Gateway().WithRoute(GatewayApp.ReadRoute, "Legacy");
        using var client = gateway.CreateClient();
        var served = new List<string>();

        async Task CallAsync()
        {
            var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
            served.Add(response.Headers.GetValues(ServedBy).Single());
        }

        await CallAsync();
        gateway.Reload((ReadMode, "Shadow"));
        await CallAsync();
        await gateway.WaitForShadowAsync(client, 1);
        gateway.Reload((ReadMode, "New"), (ReadPercent, "0"));
        await CallAsync();
        gateway.Reload((ReadPercent, "100"));
        await CallAsync();
        gateway.Reload((ReadMode, "Legacy"));
        await CallAsync();

        Assert.Equal(["legacy", "legacy", "legacy", "new", "legacy"], served);
        Assert.Equal(2, NewStub.Received.Count);
        var switches = gateway.Logs.Lines.Where(line => line.Message.StartsWith("Route invoices-read switched", StringComparison.Ordinal)).Select(line => line.Message);
        Assert.Equal(
            [
                "Route invoices-read switched from Legacy to Shadow",
                "Route invoices-read switched from Shadow to New 0%",
                "Route invoices-read switched from New 0% to New 100%",
                "Route invoices-read switched from New 100% to Legacy",
            ],
            switches);
    }

    [Theory]
    [InlineData(ReadPercent, "500", "NewPercent must be between 0 and 100")]
    [InlineData(ReadPercent, "1O", "NewPercent '1O' must be a whole number")]
    [InlineData(ReadMode, "Sideways", "Mode 'Sideways' must be Legacy, Shadow or New")]
    [InlineData(ReadMode, "2", "Mode '2' must be Legacy, Shadow or New")]
    [InlineData("Strangler:Routes:invoices-read:NewCluster", "nowhere", "does not match a cluster")]
    [InlineData("Strangler:Routes:no-such-route:Mode", "New", "does not match a route")]
    [InlineData("Strangler:Routes:invoices-read:NewPercnt", "10", "NewPercnt is not a known setting")]
    [InlineData(ReadMode, "Legacy,New", "Mode 'Legacy,New' must be Legacy, Shadow or New")]
    public async Task A_reload_that_is_not_valid_is_rejected_and_the_last_valid_switches_stay(string key, string value, string expectedError)
    {
        var gateway = Gateway().WithRoute(GatewayApp.ReadRoute, "New");
        using var client = gateway.CreateClient();
        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);

        gateway.Reload((key, value));
        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);

        Assert.Equal("new", response.Headers.GetValues(ServedBy).Single());
        var error = Assert.Single(gateway.Logs.Lines, line => line.Level == LogLevel.Error);
        Assert.StartsWith("Strangler configuration reload rejected, the last valid switches stay active:", error.Message, StringComparison.Ordinal);
        Assert.Contains(expectedError, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_switch_file_is_read_again_when_it_changes()
    {
        var directory = Directory.CreateTempSubdirectory("strangler-switch-");
        try
        {
            var file = Path.Combine(directory.FullName, "strangler.json");
            await File.WriteAllTextAsync(file, SwitchFileContent("New"), TestContext.Current.CancellationToken);
            var gateway = Gateway().With("Strangler:SwitchFile", file);
            using var client = gateway.CreateClient();

            Assert.Equal("new", await ServedByAsync(client));

            await File.WriteAllTextAsync(file, SwitchFileContent("Legacy"), TestContext.Current.CancellationToken);
            await WaitForAsync(async () => await ServedByAsync(client) == "legacy");

            await File.WriteAllTextAsync(file, SwitchFileContent("New"), TestContext.Current.CancellationToken);
            await WaitForAsync(async () => await ServedByAsync(client) == "new");

            await File.WriteAllTextAsync(file, "{ this is not json", TestContext.Current.CancellationToken);
            await WaitForAsync(() => Task.FromResult(gateway.Logs.Lines.Any(line => line.Message.Contains("The switch file could not be read", StringComparison.Ordinal))));
            gateway.Reload();
            Assert.Equal("new", await ServedByAsync(client));

            foreach (var content in new[] { "[]", """{ "Strangler": { "Routes": { "invoices-read": "Legacy" } } }""", """{ "Strangler": { "Routes": { "invoices-read": { "Mode": null } } } }""", """{ "Strangler": { "Routes": { "invoices-read": { "Mode": "Legacy", "mode": "New" } } } }""" })
            {
                var rejectedBefore = gateway.Logs.Lines.Count(line => line.Level == LogLevel.Error);
                await File.WriteAllTextAsync(file, content, TestContext.Current.CancellationToken);
                await WaitForAsync(() => Task.FromResult(gateway.Logs.Lines.Count(line => line.Level == LogLevel.Error) > rejectedBefore));
                gateway.Reload();
                Assert.Equal("new", await ServedByAsync(client));
            }

            File.Delete(file);
            await WaitForAsync(() => Task.FromResult(gateway.Logs.Lines.Any(line => line.Message.Contains("The switch file is missing", StringComparison.Ordinal))));
            gateway.Reload();
            Assert.Equal("new", await ServedByAsync(client));

            await File.WriteAllTextAsync(file, SwitchFileContent("Legacy"), TestContext.Current.CancellationToken);
            await WaitForAsync(async () => await ServedByAsync(client) == "legacy");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static string SwitchFileContent(string mode)
    {
        return $$"""{ "Strangler": { "Routes": { "invoices-read": { "Mode": "{{mode}}", "NewPercent": 100, "NewCluster": "invoices" } } } }""";
    }

    private static async Task<string> ServedByAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        return response.Headers.GetValues(ServedBy).Single();
    }

    private static async Task WaitForAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The switch file change was not picked up in 60 seconds.");
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }
}
