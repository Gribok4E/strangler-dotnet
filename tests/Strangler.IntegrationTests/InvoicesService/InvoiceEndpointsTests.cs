using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Invoices.Service.Data;
using Microsoft.Extensions.Logging;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.InvoicesService;

public class InvoiceEndpointsTests(BillingStack stack)
{
    private readonly HttpClient _client = stack.Invoices;

    [Fact]
    public async Task Get_returns_a_seeded_invoice_with_its_lines()
    {
        var response = await _client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var invoice = await response.JsonAsync();
        Assert.Equal("INV-000001", invoice.GetProperty("number").GetString());
        Assert.Equal("Northwind Bikes", invoice.GetProperty("customerName").GetString());
        Assert.Equal("Open", invoice.GetProperty("status").GetString());
        Assert.Equal("2026-01-15", invoice.GetProperty("issuedOn").GetString());
        Assert.Equal("2026-02-14", invoice.GetProperty("dueOn").GetString());
        Assert.Equal("348.00", invoice.GetProperty("subtotal").GetRawText());
        Assert.Equal("69.60", invoice.GetProperty("tax").GetRawText());
        Assert.Equal("417.60", invoice.GetProperty("total").GetRawText());
        Assert.Equal(JsonValueKind.Null, invoice.GetProperty("paidAt").ValueKind);
        Assert.Equal(2, invoice.GetProperty("lines").GetArrayLength());
        Assert.Equal("Brake pads", invoice.GetProperty("lines")[1].GetProperty("description").GetString());
    }

    [Fact]
    public async Task Get_writes_times_as_utc_with_seconds()
    {
        var invoice = await (await _client.GetAsync("/api/invoices/2", TestContext.Current.CancellationToken)).JsonAsync();

        Assert.Equal("Paid", invoice.GetProperty("status").GetString());
        Assert.Equal("2026-02-10T09:30:00Z", invoice.GetProperty("paidAt").GetString());
    }

    [Theory]
    [InlineData("/api/invoices/999999", "application/json")]
    [InlineData("/api/invoices/abc", "application/json")]
    [InlineData("/api/invoices/abc", "text/html")]
    [InlineData("/api/invoices/abc", "image/png")]
    [InlineData("/api/invoices/1/pay", "text/html")]
    public async Task Errors_are_problem_details_whatever_the_client_accepts(string path, string accept)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept", accept);

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.InRange((int)response.StatusCode, 404, 405);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/api/invoices/999999")]
    [InlineData("/api/invoices/abc")]
    public async Task Get_of_a_missing_invoice_answers_404_problem_details(string path)
    {
        var response = await _client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(404, (await response.JsonAsync()).GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task List_filters_by_customer_and_status_newest_first()
    {
        var customerId = await stack.CreateCustomerAsync(0m);
        var first = await _client.CreateInvoiceAsync(customerId);
        var second = await _client.CreateInvoiceAsync(customerId);
        (await _client.PostAsync($"/api/invoices/{first}/pay", null, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        var all = await (await _client.GetAsync($"/api/invoices?customerId={customerId}", TestContext.Current.CancellationToken)).JsonAsync();
        var paid = await (await _client.GetAsync($"/api/invoices?customerId={customerId}&status=PAID", TestContext.Current.CancellationToken)).JsonAsync();

        Assert.Equal([second, first], all.EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
        Assert.Equal([first], paid.EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
        Assert.False(all[0].TryGetProperty("lines", out _));
    }

    [Theory]
    [InlineData("customerId=abc", "customerId")]
    [InlineData("customerId=0", "customerId")]
    [InlineData("customerId=-1", "customerId")]
    [InlineData("status=bogus", "status")]
    [InlineData("status=1", "status")]
    [InlineData("status=open,cancelled", "status")]
    [InlineData("status=bogus&status=Paid", "status")]
    public async Task List_answers_400_for_a_filter_it_cannot_read(string query, string field)
    {
        var response = await _client.GetAsync("/api/invoices?" + query, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.JsonAsync()).GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    public async Task Create_answers_201_with_totals_and_a_location_that_works()
    {
        var customerId = await stack.CreateCustomerAsync(7.5m);

        var response = await _client.PostAsJsonAsync(
            "/api/invoices",
            Http.InvoiceBody(customerId, ("  Consulting  ", 3, 1.00m), ("Travel", 1, 0m)),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var invoice = await response.JsonAsync();
        var id = invoice.GetProperty("id").GetInt32();
        Assert.Equal($"/api/invoices/{id}", response.Headers.Location?.OriginalString);
        Assert.Matches("^INV-[0-9]{6}$", invoice.GetProperty("number").GetString());
        Assert.Equal("Open", invoice.GetProperty("status").GetString());
        Assert.Equal("2026-03-31", invoice.GetProperty("dueOn").GetString());
        Assert.Equal(7.5m, invoice.GetProperty("taxRate").GetDecimal());
        Assert.Equal(3.00m, invoice.GetProperty("subtotal").GetDecimal());
        Assert.Equal(0.23m, invoice.GetProperty("tax").GetDecimal());
        Assert.Equal(3.23m, invoice.GetProperty("total").GetDecimal());
        Assert.Equal("Consulting", invoice.GetProperty("lines")[0].GetProperty("description").GetString());
        Assert.Equal(2, invoice.GetProperty("lines")[1].GetProperty("lineNo").GetInt32());

        var read = await _client.GetAsync(response.Headers.Location, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(invoice.GetRawText(), (await read.JsonAsync()).GetRawText());
    }

    [Fact]
    public async Task Create_uses_today_and_30_days_when_dates_are_not_given()
    {
        var customerId = await stack.CreateCustomerAsync(0m);
        var before = DateOnly.FromDateTime(DateTime.UtcNow);

        var response = await _client.PostAsJsonAsync(
            "/api/invoices",
            new { customerId, lines = new[] { new { description = "Service", quantity = 1, unitPrice = 1m } } },
            TestContext.Current.CancellationToken);

        var after = DateOnly.FromDateTime(DateTime.UtcNow);
        var invoice = await response.JsonAsync();
        var issuedOn = DateOnly.ParseExact(invoice.GetProperty("issuedOn").GetString()!, "yyyy-MM-dd");
        Assert.InRange(issuedOn, before, after);
        Assert.Equal(issuedOn.AddDays(30), DateOnly.ParseExact(invoice.GetProperty("dueOn").GetString()!, "yyyy-MM-dd"));
    }

    [Fact]
    public async Task Create_accepts_the_largest_allowed_invoice()
    {
        var customerId = await stack.CreateCustomerAsync(100m);
        var lines = Enumerable.Repeat((new string('x', 200), 10_000, 1_000_000m), 100).ToArray();

        var response = await _client.PostAsJsonAsync("/api/invoices", Http.InvoiceBody(customerId, lines), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var invoice = await response.JsonAsync();
        Assert.Equal(100, invoice.GetProperty("lines").GetArrayLength());
        Assert.Equal(1_000_000_000_000m, invoice.GetProperty("subtotal").GetDecimal());
        Assert.Equal(2_000_000_000_000m, invoice.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Create_answers_400_with_every_field_error()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/invoices",
            new { customerId = 0, dueDays = 999, lines = new[] { new { description = "", quantity = 0, unitPrice = 1.234m } } },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var errors = (await response.JsonAsync()).GetProperty("errors");
        Assert.Equal(
            ["customerId", "dueDays", "lines[0].description", "lines[0].quantity", "lines[0].unitPrice"],
            errors.EnumerateObject().Select(e => e.Name).Order());
    }

    [Fact]
    public async Task Create_answers_400_when_the_due_date_is_after_the_last_date()
    {
        var customerId = await stack.CreateCustomerAsync(0m);

        var response = await _client.PostAsJsonAsync(
            "/api/invoices",
            new { customerId, issuedOn = "9999-12-31", dueDays = 1, lines = new[] { new { description = "Service", quantity = 1, unitPrice = 1m } } },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.JsonAsync()).GetProperty("errors").TryGetProperty("issuedOn", out _));
    }

    [Fact]
    public async Task Create_accepts_the_last_date_when_nothing_is_added()
    {
        var customerId = await stack.CreateCustomerAsync(0m);

        var response = await _client.PostAsJsonAsync(
            "/api/invoices",
            new { customerId, issuedOn = "9999-12-31", dueDays = 0, lines = new[] { new { description = "Service", quantity = 1, unitPrice = 1m } } },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("9999-12-31", (await response.JsonAsync()).GetProperty("dueOn").GetString());
    }

    [Fact]
    public async Task Create_answers_400_when_the_customer_does_not_exist()
    {
        var response = await _client.PostAsJsonAsync("/api/invoices", Http.InvoiceBody(999_999, ("Service", 1, 1m)), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.JsonAsync()).GetProperty("errors").TryGetProperty("customerId", out _));
    }

    [Theory]
    [InlineData("{ not json", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("""{"customerId":"one"}""", "application/json", HttpStatusCode.BadRequest)]
    [InlineData("""{"customerId":1}""", "text/plain", HttpStatusCode.UnsupportedMediaType)]
    public async Task Create_rejects_a_body_it_cannot_read(string body, string contentType, HttpStatusCode expected)
    {
        using var content = new StringContent(body, Encoding.UTF8, contentType);

        var response = await _client.PostAsync("/api/invoices", content, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task A_body_that_cannot_be_read_is_400_in_every_environment(string environment)
    {
        await using var app = new AppFactory<BillingDbContext>(stack.ConnectionString, environment);
        using var client = app.CreateClient();
        using var content = new StringContent("{ not json", Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/invoices", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(app.Logs.Lines, line => line.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Pay_marks_an_open_invoice_as_paid_once()
    {
        var id = await _client.CreateInvoiceAsync(await stack.CreateCustomerAsync(0m));

        var first = await _client.PostAsync($"/api/invoices/{id}/pay", null, TestContext.Current.CancellationToken);
        var second = await _client.PostAsync($"/api/invoices/{id}/pay", null, TestContext.Current.CancellationToken);
        var cancel = await _client.PostAsync($"/api/invoices/{id}/cancel", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var invoice = await first.JsonAsync();
        Assert.Equal("Paid", invoice.GetProperty("status").GetString());
        Assert.Matches("^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z$", invoice.GetProperty("paidAt").GetString());
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("application/problem+json", second.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);
    }

    [Fact]
    public async Task Cancel_marks_an_open_invoice_as_cancelled_and_blocks_payment()
    {
        var id = await _client.CreateInvoiceAsync(await stack.CreateCustomerAsync(0m));

        var cancel = await _client.PostAsync($"/api/invoices/{id}/cancel", null, TestContext.Current.CancellationToken);
        var pay = await _client.PostAsync($"/api/invoices/{id}/pay", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal("Cancelled", (await cancel.JsonAsync()).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Conflict, pay.StatusCode);
    }

    [Theory]
    [InlineData("pay")]
    [InlineData("cancel")]
    public async Task Status_change_of_a_missing_invoice_answers_404(string action)
    {
        var response = await _client.PostAsync($"/api/invoices/999999/{action}", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Only_one_of_many_payments_at_the_same_time_wins()
    {
        var id = await _client.CreateInvoiceAsync(await stack.CreateCustomerAsync(0m));

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => _client.PostAsync($"/api/invoices/{id}/pay", null, TestContext.Current.CancellationToken)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(9, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Invoices_created_at_the_same_time_by_both_applications_get_different_numbers()
    {
        var customerId = await stack.CreateCustomerAsync(0m);
        var body = Http.InvoiceBody(customerId, ("Service", 1, 1m));

        var responses = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(index => (index % 2 == 0 ? stack.Legacy : stack.Invoices).PostAsJsonAsync("/api/invoices", body, TestContext.Current.CancellationToken)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var numbers = new List<string?>();
        foreach (var response in responses)
        {
            numbers.Add((await response.JsonAsync()).GetProperty("number").GetString());
        }

        Assert.Equal(20, numbers.Distinct().Count());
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
