using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Routing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Strangler.IntegrationTests.Fixtures;

/// <summary>Hosts the gateway in memory in front of two upstream addresses.</summary>
public sealed class GatewayApp(string legacyAddress, string newAddress) : WebApplicationFactory<RouteTable>
{
    public const string ReadRoute = "invoices-read";
    public const string WriteRoute = "invoices-write";

    private readonly Dictionary<string, string?> _settings = new()
    {
        ["ReverseProxy:Clusters:legacy:Destinations:legacy:Address"] = legacyAddress,
        ["ReverseProxy:Clusters:invoices:Destinations:invoices:Address"] = newAddress,
        ["Strangler:SwitchFile"] = "",
        ["Logging:LogLevel:Gateway"] = "Debug",
    };

    public LogCollector Logs { get; } = new();

    /// <summary>Adds a setting. Call it before the first request.</summary>
    public GatewayApp With(string key, string? value)
    {
        _settings[key] = value;
        return this;
    }

    public GatewayApp WithRoute(string routeId, string mode, int newPercent = 100, string newCluster = "invoices")
    {
        return With($"Strangler:Routes:{routeId}:Mode", mode)
            .With($"Strangler:Routes:{routeId}:NewPercent", newPercent.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .With($"Strangler:Routes:{routeId}:NewCluster", newCluster);
    }

    /// <summary>Changes settings of the running gateway and reloads the configuration, like an edited file does.</summary>
    public void Reload(params (string Key, string Value)[] changes)
    {
        var configuration = (IConfigurationRoot)Services.GetRequiredService<IConfiguration>();
        foreach (var (key, value) in changes)
        {
            configuration[key] = value;
        }

        configuration.Reload();
    }

    public async Task<JsonElement> StatusAsync(HttpClient client)
    {
        return await client.GetFromJsonAsync<JsonElement>("/_strangler/status", TestContext.Current.CancellationToken);
    }

    /// <summary>Waits until the shadow worker has finished the given number of comparisons, whatever their result.</summary>
    public async Task<JsonElement> WaitForShadowAsync(HttpClient client, int finished)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var shadow = (await StatusAsync(client)).GetProperty("shadow");
            if (shadow.EnumerateObject().Sum(counter => counter.Value.GetInt64()) >= finished)
            {
                return shadow;
            }

            Assert.True(DateTime.UtcNow < deadline, $"Shadow worker did not finish {finished} comparison(s) in time: {shadow.GetRawText()}");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        foreach (var (key, value) in _settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(_settings));
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }
}
