using Invoices.Service.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Strangler.IntegrationTests.Fixtures;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(BillingStack))]

namespace Strangler.IntegrationTests.Fixtures;

/// <summary>A real SQL Server with the scripts of <c>db/</c>, plus the legacy application and the new service on real ports.</summary>
public sealed class BillingStack : IAsyncLifetime
{
    public const string SqlServerImage = "mcr.microsoft.com/mssql/server:2022-CU27-ubuntu-22.04";

    private readonly MsSqlContainer _sql = new MsSqlBuilder(SqlServerImage).Build();
    private AppFactory<Legacy.App.Startup>? _legacy;
    private AppFactory<BillingDbContext>? _invoices;

    public string ConnectionString { get; private set; } = string.Empty;

    public string LegacyAddress { get; private set; } = string.Empty;

    public string InvoicesAddress { get; private set; } = string.Empty;

    public HttpClient Legacy { get; private set; } = null!;

    public HttpClient Invoices { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _sql.StartAsync();

        foreach (var script in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "db"), "*.sql").Order(StringComparer.Ordinal))
        {
            var result = await _sql.ExecScriptAsync(await File.ReadAllTextAsync(script));
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"Script {Path.GetFileName(script)} failed: {result.Stderr} {result.Stdout}");
            }
        }

        ConnectionString = new SqlConnectionStringBuilder(_sql.GetConnectionString()) { InitialCatalog = "Billing" }.ConnectionString;

        _legacy = new AppFactory<Legacy.App.Startup>(ConnectionString);
        _invoices = new AppFactory<BillingDbContext>(ConnectionString);
        LegacyAddress = _legacy.Start();
        InvoicesAddress = _invoices.Start();
        Legacy = new HttpClient { BaseAddress = new Uri(LegacyAddress) };
        Invoices = new HttpClient { BaseAddress = new Uri(InvoicesAddress) };
    }

    public async ValueTask DisposeAsync()
    {
        Legacy?.Dispose();
        Invoices?.Dispose();
        if (_legacy is not null)
        {
            await _legacy.DisposeAsync();
        }

        if (_invoices is not null)
        {
            await _invoices.DisposeAsync();
        }

        await _sql.DisposeAsync();
    }
}

/// <summary>Hosts one of the applications on a free local port.</summary>
public sealed class AppFactory<TMarker>(string? connectionString, string environment = "Testing") : WebApplicationFactory<TMarker>
    where TMarker : class
{
    public LogCollector Logs { get; } = new();

    public string Start()
    {
        UseKestrel(0);
        StartServer();
        return Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:Billing"] = connectionString }));
    }
}
