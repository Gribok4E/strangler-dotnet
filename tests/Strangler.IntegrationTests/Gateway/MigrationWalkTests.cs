using System.Net;
using System.Net.Http.Json;
using Gateway.Comparison;
using Microsoft.Extensions.Logging;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Gateway;

/// <summary>Walks the whole migration through the gateway with the real applications and a real database.</summary>
public class MigrationWalkTests(BillingStack stack)
{
    private const string ServedBy = "X-Served-By";
    private const string ReadMode = "Strangler:Routes:invoices-read:Mode";
    private const string WriteMode = "Strangler:Routes:invoices-write:Mode";
    private static readonly Dictionary<string, string> NoHeaders = [];

    [Fact]
    public async Task Invoices_move_from_legacy_to_the_new_service_and_back_without_a_restart()
    {
        await using var gateway = new GatewayApp(stack.LegacyAddress, stack.InvoicesAddress);
        using var client = gateway.CreateClient();
        var customerId = await stack.CreateCustomerAsync(20m);
        var body = Http.InvoiceBody(customerId, ("Service", 2, 149.50m));

        var createdByLegacy = await client.PostAsJsonAsync("/api/invoices", body, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, createdByLegacy.StatusCode);
        Assert.Equal("legacy", createdByLegacy.Headers.GetValues(ServedBy).Single());
        var legacyInvoice = createdByLegacy.Headers.Location!.OriginalString;

        gateway.Reload((ReadMode, "Shadow"));
        var shadowedRead = await client.GetAsync(legacyInvoice, TestContext.Current.CancellationToken);
        var shadowedList = await client.GetAsync($"/api/invoices?customerId={customerId}", TestContext.Current.CancellationToken);
        var shadowedMissing = await client.GetAsync("/api/invoices/999999", TestContext.Current.CancellationToken);
        var shadowedBadFilter = await client.GetAsync("/api/invoices?status=bogus", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 4);
        Assert.All([shadowedRead, shadowedList, shadowedMissing, shadowedBadFilter], r => Assert.Equal("legacy", r.Headers.GetValues(ServedBy).Single()));
        Assert.Equal(HttpStatusCode.OK, shadowedBadFilter.StatusCode);
        Assert.Equal(2, shadow.GetProperty("matched").GetInt64());
        Assert.Equal(2, shadow.GetProperty("acceptedDifferences").GetInt64());
        Assert.Equal(0, shadow.GetProperty("mismatched").GetInt64());
        Assert.DoesNotContain(gateway.Logs.Lines, line => line.Level >= LogLevel.Warning);
        Assert.Contains(gateway.Logs.Lines, line => line.Message.StartsWith("Accepted shadow difference (invalid-list-filter)", StringComparison.Ordinal));
        Assert.Contains(gateway.Logs.Lines, line => line.Message.StartsWith("Accepted shadow difference (error-body)", StringComparison.Ordinal));

        gateway.Reload((ReadMode, "New"));
        var readByNew = await client.GetAsync(legacyInvoice, TestContext.Current.CancellationToken);
        Assert.Equal("new", readByNew.Headers.GetValues(ServedBy).Single());
        Assert.Empty(ResponseComparer.Compare(
            new RequestInfo("GET", legacyInvoice),
            new ResponseSnapshot(200, NoHeaders, await createdByLegacy.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)),
            new ResponseSnapshot((int)readByNew.StatusCode, NoHeaders, await readByNew.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken))).Differences);

        gateway.Reload((WriteMode, "New"));
        var createdByNew = await client.PostAsJsonAsync("/api/invoices", body, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, createdByNew.StatusCode);
        Assert.Equal("new", createdByNew.Headers.GetValues(ServedBy).Single());
        var paidByNew = await client.PostAsync(createdByNew.Headers.Location!.OriginalString + "/pay", null, TestContext.Current.CancellationToken);
        Assert.Equal("Paid", (await paidByNew.JsonAsync()).GetProperty("status").GetString());
        var customers = await client.GetAsync($"/api/customers/{customerId}", TestContext.Current.CancellationToken);
        Assert.Equal("legacy", customers.Headers.GetValues(ServedBy).Single());
        Assert.Equal(HttpStatusCode.OK, customers.StatusCode);

        gateway.Reload((ReadMode, "Legacy"), (WriteMode, "Legacy"));
        var readAfterRollback = await client.GetAsync(createdByNew.Headers.Location, TestContext.Current.CancellationToken);
        var payAfterRollback = await client.PostAsync(createdByNew.Headers.Location!.OriginalString + "/pay", null, TestContext.Current.CancellationToken);
        Assert.Equal("legacy", readAfterRollback.Headers.GetValues(ServedBy).Single());
        Assert.Equal("Paid", (await readAfterRollback.JsonAsync()).GetProperty("status").GetString());
        Assert.Equal("legacy", payAfterRollback.Headers.GetValues(ServedBy).Single());
        Assert.Equal(HttpStatusCode.Conflict, payAfterRollback.StatusCode);
    }
}
