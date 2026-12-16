using System.Net;
using Invoices.Service.Data;
using Microsoft.Extensions.Logging;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.InvoicesService;

public class InvoiceFailureTests
{
    private const string UnreachableDatabase = "Server=127.0.0.1,1;Database=Billing;User Id=sa;Password=not-used;Connect Timeout=2;TrustServerCertificate=True";

    [Fact]
    public async Task Database_down_answers_503_with_a_fixed_text()
    {
        await using var app = new AppFactory<BillingDbContext>(UnreachableDatabase);
        using var client = app.CreateClient();

        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Database is not available", body, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", body, StringComparison.Ordinal);
        var problems = app.Logs.Lines.Where(line => line.Level >= LogLevel.Warning).ToList();
        var warning = Assert.Single(problems);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.False(warning.HasException);
        Assert.StartsWith("Database call failed", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Database_down_makes_ready_fail_but_not_live()
    {
        await using var app = new AppFactory<BillingDbContext>(UnreachableDatabase);
        using var client = app.CreateClient();

        var ready = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);
        var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    [Fact]
    public async Task Missing_connection_string_stops_the_start()
    {
        await using var app = new AppFactory<BillingDbContext>(connectionString: "");

        var exception = Assert.Throws<InvalidOperationException>(() => app.CreateClient());

        Assert.Contains("ConnectionStrings:Billing", exception.Message, StringComparison.Ordinal);
    }
}
