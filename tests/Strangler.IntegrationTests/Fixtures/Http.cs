using System.Net.Http.Json;
using System.Text.Json;
using Gateway.Comparison;

namespace Strangler.IntegrationTests.Fixtures;

public static class Http
{
    public static async Task<ResponseSnapshot> SnapshotAsync(HttpResponseMessage response)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in KnownDifferences.ComparedHeaders)
        {
            if (response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values))
            {
                headers[name] = string.Join(",", values);
            }
        }

        return new ResponseSnapshot((int)response.StatusCode, headers, await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response)
    {
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public static async Task<int> CreateCustomerAsync(this BillingStack stack, decimal taxRatePercent)
    {
        var response = await stack.Legacy.PostAsJsonAsync(
            "/api/customers",
            new { name = "Test customer " + Guid.NewGuid().ToString("N")[..8], email = "test@customer.example", taxRatePercent },
            TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.JsonAsync()).GetProperty("id").GetInt32();
    }

    public static object InvoiceBody(int customerId, params (string Description, int Quantity, decimal UnitPrice)[] lines)
    {
        return new
        {
            customerId,
            issuedOn = "2026-03-01",
            dueDays = 30,
            lines = lines.Select(line => new { description = line.Description, quantity = line.Quantity, unitPrice = line.UnitPrice }),
        };
    }

    public static async Task<int> CreateInvoiceAsync(this HttpClient client, int customerId)
    {
        var response = await client.PostAsJsonAsync("/api/invoices", InvoiceBody(customerId, ("Service", 2, 12.50m)), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.JsonAsync()).GetProperty("id").GetInt32();
    }
}
