using Gateway.Comparison;

namespace Strangler.UnitTests;

public class KnownDifferencesTests
{
    private const string LegacyError = """{"error":"Invoice not found"}""";
    private const string Problem = """{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Invoice not found","status":404}""";
    private const string ProblemType = "application/problem+json";

    [Fact]
    public void Rule_ids_are_unique_and_have_a_reason()
    {
        Assert.Equal(KnownDifferences.Accepted.Count, KnownDifferences.Accepted.Select(rule => rule.Id).Distinct().Count());
        Assert.All(KnownDifferences.Accepted, rule => Assert.False(string.IsNullOrWhiteSpace(rule.Reason)));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(499)]
    public void Error_body_shape_is_accepted_when_the_status_is_the_same(int status)
    {
        var result = ResponseComparer.Compare(
            new RequestInfo("GET", "/api/invoices/9"),
            ResponseComparerTests.Json(status, LegacyError),
            ResponseComparerTests.Json(status, Problem, ProblemType));

        Assert.NotEmpty(result.Differences);
        Assert.All(result.Differences, difference => Assert.Equal(KnownDifferences.ErrorBody, difference.AcceptedBy));
        Assert.True(result.IsMatch);
    }

    [Theory]
    [InlineData(404, 400, ProblemType)]
    [InlineData(500, 500, ProblemType)]
    [InlineData(503, 503, ProblemType)]
    [InlineData(404, 404, "application/json")]
    [InlineData(404, 404, "text/html")]
    [InlineData(200, 200, ProblemType)]
    public void Error_body_shape_is_not_accepted_for_other_statuses_or_other_content(int legacyStatus, int newStatus, string newContentType)
    {
        var result = ResponseComparer.Compare(
            new RequestInfo("GET", "/api/invoices/9"),
            ResponseComparerTests.Json(legacyStatus, LegacyError),
            ResponseComparerTests.Json(newStatus, Problem, newContentType));

        Assert.False(result.IsMatch);
        Assert.All(result.Differences, difference => Assert.Null(difference.AcceptedBy));
    }

    [Fact]
    public void A_body_difference_of_a_success_response_is_not_accepted()
    {
        var result = ResponseComparer.Compare(
            new RequestInfo("GET", "/api/invoices/9"),
            ResponseComparerTests.Json(200, """{"total":1}"""),
            ResponseComparerTests.Json(200, """{"total":2}"""));

        Assert.False(result.IsMatch);
    }

    [Theory]
    [InlineData("?status=bogus")]
    [InlineData("status=bogus")]
    [InlineData("?status=open,cancelled")]
    [InlineData("?status=bogus&status=Paid")]
    [InlineData("?status=1")]
    [InlineData("?customerId=abc")]
    [InlineData("?customerId=0")]
    [InlineData("?customerId=-1")]
    [InlineData("?customerId=x&customerId=2")]
    [InlineData("?customerId=1&status=bogus")]
    [InlineData("?CUSTOMERID=x")]
    public void A_list_filter_that_cannot_be_read_is_accepted(string query)
    {
        Assert.True(KnownDifferences.HasInvalidListFilter(query));

        var result = ResponseComparer.Compare(
            new RequestInfo("GET", "/api/invoices", query),
            ResponseComparerTests.Json(200, "[]"),
            ResponseComparerTests.Json(400, Problem, ProblemType));

        Assert.True(result.IsMatch);
        Assert.All(result.Differences, difference => Assert.Equal(KnownDifferences.InvalidListFilter, difference.AcceptedBy));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?")]
    [InlineData("?customerId=1")]
    [InlineData("?customerId=")]
    [InlineData("?status=")]
    [InlineData("?status=paid")]
    [InlineData("?status=%20Open%20")]
    [InlineData("?customerId=7&status=CANCELLED")]
    [InlineData("?page=abc")]
    [InlineData("?status=Open&status=bogus")]
    [InlineData("?status=&status=bogus")]
    [InlineData("?customerId=1&customerId=x")]
    public void A_400_for_a_list_with_a_valid_filter_is_not_accepted(string query)
    {
        Assert.False(KnownDifferences.HasInvalidListFilter(query));

        var result = ResponseComparer.Compare(
            new RequestInfo("GET", "/api/invoices", query),
            ResponseComparerTests.Json(200, "[]"),
            ResponseComparerTests.Json(400, Problem, ProblemType));

        Assert.False(result.IsMatch);
    }

    [Theory]
    [InlineData("GET", "/api/invoices/5", 200, 400)]
    [InlineData("POST", "/api/invoices", 200, 400)]
    [InlineData("GET", "/api/invoices", 200, 404)]
    [InlineData("GET", "/api/invoices", 200, 500)]
    [InlineData("GET", "/api/customers", 200, 400)]
    public void Invalid_list_filter_is_accepted_only_for_200_against_400_on_the_invoice_list(string method, string path, int legacyStatus, int newStatus)
    {
        var result = ResponseComparer.Compare(
            new RequestInfo(method, path, "?status=bogus"),
            ResponseComparerTests.Json(legacyStatus, "[]"),
            ResponseComparerTests.Json(newStatus, Problem, ProblemType));

        Assert.False(result.IsMatch);
    }

    [Theory]
    [InlineData("customerId", KnownDifferences.CreateUnknownCustomer)]
    [InlineData("issuedOn", KnownDifferences.CreateDueDateOverflow)]
    public void A_legacy_500_on_create_is_accepted_when_the_new_service_names_the_field(string field, string rule)
    {
        var result = ResponseComparer.Compare(
            new RequestInfo("POST", "/api/invoices"),
            ResponseComparerTests.Json(500, """{"error":"Unexpected error"}"""),
            ResponseComparerTests.Json(400, "{\"status\":400,\"errors\":{\"" + field + "\":[\"text\"]}}", ProblemType));

        Assert.True(result.IsMatch);
        Assert.All(result.Differences, difference => Assert.Equal(rule, difference.AcceptedBy));
    }

    [Theory]
    [InlineData("POST", "/api/invoices", 500, 400, """{"status":400,"errors":{"lines":["text"]}}""")]
    [InlineData("POST", "/api/invoices", 500, 400, """{"status":400}""")]
    [InlineData("POST", "/api/invoices", 500, 400, "not json")]
    [InlineData("POST", "/api/invoices", 500, 404, """{"status":404,"errors":{"customerId":["text"]}}""")]
    [InlineData("POST", "/api/invoices", 500, 201, """{"errors":{"customerId":["text"]}}""")]
    [InlineData("POST", "/api/invoices/1/pay", 500, 400, """{"status":400,"errors":{"customerId":["text"]}}""")]
    [InlineData("GET", "/api/invoices", 500, 400, """{"status":400,"errors":{"customerId":["text"]}}""")]
    public void Any_other_legacy_500_is_not_accepted(string method, string path, int legacyStatus, int newStatus, string newBody)
    {
        var result = ResponseComparer.Compare(
            new RequestInfo(method, path),
            ResponseComparerTests.Json(legacyStatus, """{"error":"Unexpected error"}"""),
            ResponseComparerTests.Json(newStatus, newBody, ProblemType));

        Assert.False(result.IsMatch);
    }

    [Theory]
    [InlineData("open", "Open")]
    [InlineData(" PAID ", "Paid")]
    [InlineData("Cancelled", "Cancelled")]
    [InlineData("Open,Paid", null)]
    [InlineData("0", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Status_names_are_matched_exactly(string? text, string? expected)
    {
        Assert.Equal(expected, KnownDifferences.StatusName(text));
    }
}
