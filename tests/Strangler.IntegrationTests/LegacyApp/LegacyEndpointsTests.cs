using System.Net;
using System.Net.Http.Json;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.LegacyApp;

public class LegacyEndpointsTests(BillingStack stack)
{
    private readonly HttpClient _client = stack.Legacy;

    [Fact]
    public async Task Customers_can_be_created_read_and_listed()
    {
        var create = await _client.PostAsJsonAsync(
            "/api/customers",
            new { name = "Quiet Harbor Books", email = "books@quiet-harbor.example", taxRatePercent = 5.5m },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var id = (await create.JsonAsync()).GetProperty("id").GetInt32();
        Assert.Equal($"/api/customers/{id}", create.Headers.Location?.OriginalString);

        var read = await _client.GetAsync(create.Headers.Location, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        var customer = await read.JsonAsync();
        Assert.Equal("Quiet Harbor Books", customer.GetProperty("name").GetString());
        Assert.Equal("5.50", customer.GetProperty("taxRatePercent").GetRawText());

        var list = await (await _client.GetAsync("/api/customers", TestContext.Current.CancellationToken)).JsonAsync();
        Assert.Contains(list.EnumerateArray(), c => c.GetProperty("id").GetInt32() == id);
    }

    [Theory]
    [InlineData("", "a@b.example", 0)]
    [InlineData("Name", "no-at-sign", 0)]
    [InlineData("Name", "a@b.example", 101)]
    [InlineData("Name", "a@b.example", 1.234)]
    public async Task Customer_create_answers_400_for_bad_input(string name, string email, decimal taxRatePercent)
    {
        var response = await _client.PostAsJsonAsync("/api/customers", new { name, email, taxRatePercent }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.JsonAsync()).TryGetProperty("error", out _));
    }

    [Fact]
    public async Task Missing_customer_answers_404()
    {
        var response = await _client.GetAsync("/api/customers/999999", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Invoice_errors_use_the_legacy_error_shape()
    {
        var response = await _client.GetAsync("/api/invoices/999999", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Invoice not found", (await response.JsonAsync()).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Invoice_create_fails_with_500_when_the_customer_does_not_exist()
    {
        var response = await _client.PostAsJsonAsync("/api/invoices", Http.InvoiceBody(999_999, ("Service", 1, 1m)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("""{"error":"Unexpected error"}""", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Invoice_create_accepts_the_largest_allowed_invoice()
    {
        var customerId = await stack.CreateCustomerAsync(100m);
        var lines = Enumerable.Repeat((new string('x', 200), 10_000, 1_000_000m), 100).ToArray();

        var response = await _client.PostAsJsonAsync("/api/invoices", Http.InvoiceBody(customerId, lines), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2_000_000_000_000m, (await response.JsonAsync()).GetProperty("total").GetDecimal());
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_answer_200(string path)
    {
        var response = await _client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
