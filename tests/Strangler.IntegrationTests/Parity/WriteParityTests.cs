using System.Globalization;
using Gateway.Comparison;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Parity;

public class WriteParityTests(BillingStack stack)
{
    private readonly ParityRunner _parity = new(stack);

    [Theory]
    [InlineData("20", 2, "149.50")]
    [InlineData("10", 1, "0.25")]
    [InlineData("10", 1, "0.35")]
    [InlineData("10", 1, "0.45")]
    [InlineData("2.5", 1, "1.00")]
    [InlineData("7.5", 3, "1.00")]
    [InlineData("0", 7, "19.99")]
    [InlineData("100", 1, "0.01")]
    [InlineData("33.33", 3, "33.33")]
    [InlineData("12.5", 1, "0.04")]
    [InlineData("0.01", 1, "50.00")]
    public async Task Create_gives_the_same_invoice_and_the_same_rounding(string taxRate, int quantity, string unitPrice)
    {
        var customerId = await stack.CreateCustomerAsync(decimal.Parse(taxRate, CultureInfo.InvariantCulture));

        var outcome = await _parity.PostJsonAsync(
            "/api/invoices",
            Http.InvoiceBody(customerId, ("Service", quantity, decimal.Parse(unitPrice, CultureInfo.InvariantCulture))));

        ParityAssert.Same(outcome, 201);
        await AssertStoredTheSameAsync(outcome);
    }

    [Fact]
    public async Task Create_with_many_lines_and_text_that_needs_care_gives_the_same_invoice()
    {
        var customerId = await stack.CreateCustomerAsync(20m);

        var outcome = await _parity.PostJsonAsync(
            "/api/invoices",
            Http.InvoiceBody(
                customerId,
                ("  padded  ", 1, 10m),
                ("Ünïcödé ✓ 請求書", 2, 0.99m),
                ("<script>alert(1)</script> \"quoted\" 'single' \\ back", 3, 0m),
                ("line\nbreak\ttab", 10_000, 1_000_000m)));

        ParityAssert.Same(outcome, 201);
        await AssertStoredTheSameAsync(outcome);
    }

    [Fact]
    public async Task Create_of_the_largest_allowed_invoice_gives_the_same_invoice()
    {
        var customerId = await stack.CreateCustomerAsync(100m);
        var lines = Enumerable.Repeat((new string('x', 200), 10_000, 1_000_000m), 100).ToArray();

        var outcome = await _parity.PostJsonAsync("/api/invoices", Http.InvoiceBody(customerId, lines));

        ParityAssert.Same(outcome, 201);
        await AssertStoredTheSameAsync(outcome);
    }

    [Fact]
    public async Task Create_without_dates_uses_the_same_defaults()
    {
        var customerId = await stack.CreateCustomerAsync(0m);

        var body = new { customerId, lines = new[] { new { description = "Service", quantity = 1, unitPrice = 1m } } };

        var outcome = await _parity.PostJsonAsync("/api/invoices", body);
        if (!outcome.Result.IsMatch)
        {
            outcome = await _parity.PostJsonAsync("/api/invoices", body);
        }

        ParityAssert.Same(outcome, 201);
    }

    [Fact]
    public async Task Create_reads_numbers_written_as_text_on_both_sides()
    {
        var customerId = await stack.CreateCustomerAsync(20m);
        var body = $$"""{"customerId":"{{customerId}}","issuedOn":"2026-03-01","dueDays":"10","lines":[{"description":"a","quantity":"2","unitPrice":"1.50"}]}""";

        ParityAssert.Same(await _parity.PostRawAsync("/api/invoices", body, "application/json"), 201);
    }

    [Theory]
    [InlineData("""{"customerId":0,"lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":-4,"lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1}""")]
    [InlineData("""{"customerId":1,"lines":null}""")]
    [InlineData("""{"customerId":1,"lines":[]}""")]
    [InlineData("""{"customerId":1,"lines":[null]}""")]
    [InlineData("""{"customerId":1,"lines":[{}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"   ","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"a","quantity":0,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"a","quantity":10001,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"a","quantity":1,"unitPrice":-0.01}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"a","quantity":1,"unitPrice":1000000.01}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"a","quantity":1,"unitPrice":1.234}]}""")]
    [InlineData("""{"customerId":1,"dueDays":-1,"lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"dueDays":366,"lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"issuedOn":"01.03.2026","lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"issuedOn":"","lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"issuedOn":"2026-02-30","lines":[{"description":"a","quantity":1,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"a","quantity":1.5,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"lines":[{"description":"a","quantity":99999999999,"unitPrice":1}]}""")]
    [InlineData("""{"customerId":1,"lines":"none"}""")]
    [InlineData("{ not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("")]
    public async Task Create_rejects_the_same_bodies_with_400(string body)
    {
        ParityAssert.SameExceptFor(await _parity.PostRawAsync("/api/invoices", body, "application/json"), KnownDifferences.ErrorBody, 400, 400);
    }

    [Fact]
    public async Task Create_rejects_too_many_lines_and_too_long_text_on_both_sides()
    {
        var customerId = await stack.CreateCustomerAsync(0m);
        var tooMany = Enumerable.Repeat(("Service", 1, 1m), 101).ToArray();

        ParityAssert.SameExceptFor(
            await _parity.PostJsonAsync("/api/invoices", Http.InvoiceBody(customerId, tooMany)),
            KnownDifferences.ErrorBody,
            400,
            400);
        ParityAssert.SameExceptFor(
            await _parity.PostJsonAsync("/api/invoices", Http.InvoiceBody(customerId, (new string('x', 201), 1, 1m))),
            KnownDifferences.ErrorBody,
            400,
            400);
    }

    [Fact]
    public async Task Create_with_a_wrong_content_type_answers_415_on_both_sides()
    {
        var outcome = await _parity.PostRawAsync("/api/invoices", """{"customerId":1}""", "text/plain");

        ParityAssert.SameExceptFor(outcome, KnownDifferences.ErrorBody, 415, 415);
    }

    [Theory]
    [InlineData("text/json")]
    [InlineData("TEXT/JSON")]
    [InlineData("application/json")]
    [InlineData("application/vnd.api+json")]
    public async Task Create_reads_every_json_content_type_the_legacy_application_reads(string contentType)
    {
        var customerId = await stack.CreateCustomerAsync(0m);
        var body = $$"""{"customerId":{{customerId}},"issuedOn":"2026-03-01","lines":[{"description":"a","quantity":1,"unitPrice":1}]}""";

        ParityAssert.Same(await _parity.PostRawAsync("/api/invoices", body, contentType), 201);
    }

    [Fact]
    public async Task Create_without_a_content_type_answers_415_on_both_sides()
    {
        using var legacyRequest = new HttpRequestMessage(HttpMethod.Post, "/api/invoices");
        using var newRequest = new HttpRequestMessage(HttpMethod.Post, "/api/invoices");

        var legacy = await stack.Legacy.SendAsync(legacyRequest, TestContext.Current.CancellationToken);
        var @new = await stack.Invoices.SendAsync(newRequest, TestContext.Current.CancellationToken);

        Assert.Equal(415, (int)legacy.StatusCode);
        Assert.Equal(415, (int)@new.StatusCode);
    }

    [Fact]
    public async Task Create_for_an_unknown_customer_is_an_accepted_difference()
    {
        var outcome = await _parity.PostJsonAsync("/api/invoices", Http.InvoiceBody(999_999, ("Service", 1, 1m)));

        ParityAssert.SameExceptFor(outcome, KnownDifferences.CreateUnknownCustomer, 500, 400);
    }

    [Fact]
    public async Task Create_with_a_due_date_after_the_last_date_is_an_accepted_difference()
    {
        var customerId = await stack.CreateCustomerAsync(0m);

        var outcome = await _parity.PostJsonAsync(
            "/api/invoices",
            new { customerId, issuedOn = "9999-12-31", dueDays = 30, lines = new[] { new { description = "Service", quantity = 1, unitPrice = 1m } } });

        ParityAssert.SameExceptFor(outcome, KnownDifferences.CreateDueDateOverflow, 500, 400);
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("1999-12-31")]
    [InlineData("9999-12-01")]
    public async Task Create_accepts_the_same_range_of_dates(string issuedOn)
    {
        var customerId = await stack.CreateCustomerAsync(0m);

        var outcome = await _parity.PostJsonAsync(
            "/api/invoices",
            new { customerId, issuedOn, dueDays = 30, lines = new[] { new { description = "Service", quantity = 1, unitPrice = 1m } } });

        ParityAssert.Same(outcome, 201);
    }

    [Theory]
    [InlineData("pay")]
    [InlineData("cancel")]
    public async Task Status_changes_give_the_same_answers_for_every_state(string action)
    {
        var customerId = await stack.CreateCustomerAsync(20m);
        var forLegacy = await stack.Legacy.CreateInvoiceAsync(customerId);
        var forNew = await stack.Invoices.CreateInvoiceAsync(customerId);

        var first = await _parity.PostAsync($"/api/invoices/{forLegacy}/{action}", $"/api/invoices/{forNew}/{action}");
        var repeated = await _parity.PostAsync($"/api/invoices/{forLegacy}/{action}", $"/api/invoices/{forNew}/{action}");
        var other = action == "pay" ? "cancel" : "pay";
        var afterwards = await _parity.PostAsync($"/api/invoices/{forLegacy}/{other}", $"/api/invoices/{forNew}/{other}");

        ParityAssert.Same(first, 200);
        ParityAssert.SameExceptFor(repeated, KnownDifferences.ErrorBody, 409, 409);
        ParityAssert.SameExceptFor(afterwards, KnownDifferences.ErrorBody, 409, 409);
        ParityAssert.Same(await _parity.GetAsync($"/api/invoices/{forLegacy}"), 200);
        ParityAssert.Same(await _parity.GetAsync($"/api/invoices/{forNew}"), 200);
    }

    [Theory]
    [InlineData("/api/invoices/999999/pay")]
    [InlineData("/api/invoices/999999/cancel")]
    [InlineData("/api/invoices/abc/pay")]
    [InlineData("/api/invoices/1/refund")]
    public async Task Status_changes_of_missing_invoices_answer_404_on_both_sides(string path)
    {
        ParityAssert.SameExceptFor(await _parity.PostAsync(path, path), KnownDifferences.ErrorBody, 404, 404);
    }

    [Theory]
    [InlineData("PUT", "/api/invoices/1")]
    [InlineData("DELETE", "/api/invoices/1")]
    [InlineData("PATCH", "/api/invoices/1")]
    [InlineData("GET", "/api/invoices/1/pay")]
    public async Task Methods_that_are_not_supported_answer_405_on_both_sides(string method, string path)
    {
        using var legacyRequest = new HttpRequestMessage(new HttpMethod(method), path);
        using var newRequest = new HttpRequestMessage(new HttpMethod(method), path);

        var legacy = await stack.Legacy.SendAsync(legacyRequest, TestContext.Current.CancellationToken);
        var @new = await stack.Invoices.SendAsync(newRequest, TestContext.Current.CancellationToken);

        Assert.Equal(405, (int)legacy.StatusCode);
        Assert.Equal(405, (int)@new.StatusCode);
    }

    private async Task AssertStoredTheSameAsync(ParityRunner.Outcome created)
    {
        var legacyId = (await created.Legacy.JsonAsync()).GetProperty("id").GetInt32();
        var newId = (await created.New.JsonAsync()).GetProperty("id").GetInt32();

        Assert.Equal($"/api/invoices/{legacyId}", created.Legacy.Headers.Location?.OriginalString);
        Assert.Equal($"/api/invoices/{newId}", created.New.Headers.Location?.OriginalString);
        ParityAssert.Same(await _parity.GetAsync($"/api/invoices/{legacyId}"), 200);
        ParityAssert.Same(await _parity.GetAsync($"/api/invoices/{newId}"), 200);
    }
}
