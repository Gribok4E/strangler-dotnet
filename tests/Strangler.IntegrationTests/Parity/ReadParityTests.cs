using Gateway.Comparison;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Parity;

public class ReadParityTests(BillingStack stack)
{
    private readonly ParityRunner _parity = new(stack);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Seeded_invoices_read_the_same(int id)
    {
        ParityAssert.Same(await _parity.GetAsync($"/api/invoices/{id}"), 200);
    }

    [Theory]
    [InlineData("/api/invoices/999999")]
    [InlineData("/api/invoices/0")]
    [InlineData("/api/invoices/abc")]
    [InlineData("/api/invoices/1/lines")]
    [InlineData("/api/invoices/99999999999999999999")]
    public async Task Missing_invoices_answer_404_on_both_sides(string path)
    {
        ParityAssert.SameExceptFor(await _parity.GetAsync(path), KnownDifferences.ErrorBody, 404, 404);
    }

    [Fact]
    public async Task Lists_read_the_same_for_every_filter()
    {
        var customerId = await stack.CreateCustomerAsync(20m);
        var open = await stack.Legacy.CreateInvoiceAsync(customerId);
        var paid = await stack.Invoices.CreateInvoiceAsync(customerId);
        var cancelled = await stack.Legacy.CreateInvoiceAsync(customerId);
        (await stack.Invoices.PostAsync($"/api/invoices/{paid}/pay", null, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        (await stack.Legacy.PostAsync($"/api/invoices/{cancelled}/cancel", null, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        Assert.True(open > 0);

        foreach (var query in new[] { "", "&status=Open", "&status=paid", "&status=CANCELLED", "&status=%20Paid%20", "&status=", "&unknown=1", "&status=Paid&status=Open", "&status=&status=Open", "&customerId=1", "&status=Open&status=bogus" })
        {
            var outcome = await _parity.GetAsync($"/api/invoices?customerId={customerId}{query}");

            ParityAssert.Same(outcome, 200);
            Assert.NotEqual(0, (await outcome.Legacy.JsonAsync()).GetArrayLength());
        }
    }

    [Fact]
    public async Task A_customer_without_invoices_reads_as_an_empty_list()
    {
        var customerId = await stack.CreateCustomerAsync(0m);

        var outcome = await _parity.GetAsync($"/api/invoices?customerId={customerId}");

        ParityAssert.Same(outcome, 200);
        Assert.Equal("[]", await outcome.New.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("application/xml")]
    [InlineData("image/png")]
    public async Task Errors_are_the_same_whatever_the_client_accepts(string accept)
    {
        foreach (var path in new[] { "/api/invoices/abc", "/api/invoices/999999", "/api/invoices/1/pay" })
        {
            using var legacyRequest = new HttpRequestMessage(HttpMethod.Get, path);
            using var newRequest = new HttpRequestMessage(HttpMethod.Get, path);
            legacyRequest.Headers.Add("Accept", accept);
            newRequest.Headers.Add("Accept", accept);

            var legacy = await stack.Legacy.SendAsync(legacyRequest, TestContext.Current.CancellationToken);
            var @new = await stack.Invoices.SendAsync(newRequest, TestContext.Current.CancellationToken);
            var result = ResponseComparer.Compare(new RequestInfo("GET", path), await Http.SnapshotAsync(legacy), await Http.SnapshotAsync(@new));

            Assert.True(result.IsMatch, path);
        }
    }

    [Fact]
    public async Task Empty_filters_mean_no_filter_on_both_sides()
    {
        var outcome = await _parity.GetAsync("/api/invoices?customerId=&status=");

        Assert.Equal(200, (int)outcome.Legacy.StatusCode);
        Assert.Equal(200, (int)outcome.New.StatusCode);
    }

    [Theory]
    [InlineData("customerId=abc")]
    [InlineData("customerId=0")]
    [InlineData("status=open,cancelled")]
    [InlineData("status=bogus&status=Paid")]
    [InlineData("customerId=-1")]
    [InlineData("customerId=1.5")]
    [InlineData("status=bogus")]
    [InlineData("status=1")]
    public async Task A_filter_that_cannot_be_read_is_an_accepted_difference(string query)
    {
        ParityAssert.SameExceptFor(await _parity.GetAsync("/api/invoices?" + query), KnownDifferences.InvalidListFilter, 200, 400);
    }

    [Fact]
    public async Task An_invoice_written_by_one_side_reads_the_same_on_both_sides()
    {
        var customerId = await stack.CreateCustomerAsync(7.5m);
        var byLegacy = await stack.Legacy.CreateInvoiceAsync(customerId);
        var byNew = await stack.Invoices.CreateInvoiceAsync(customerId);
        (await stack.Legacy.PostAsync($"/api/invoices/{byNew}/pay", null, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        (await stack.Invoices.PostAsync($"/api/invoices/{byLegacy}/pay", null, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        ParityAssert.Same(await _parity.GetAsync($"/api/invoices/{byLegacy}"), 200);
        ParityAssert.Same(await _parity.GetAsync($"/api/invoices/{byNew}"), 200);
    }
}
