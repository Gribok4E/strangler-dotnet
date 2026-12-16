using System.Text;
using Gateway.Comparison;

namespace Strangler.UnitTests;

public class ResponseComparerTests
{
    private static readonly RequestInfo GetInvoice = new("GET", "/api/invoices/1");

    [Fact]
    public void Equal_responses_have_no_differences()
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, """{"id":1,"total":10.50}"""), Json(200, """{"id":1,"total":10.50}"""));

        Assert.Empty(result.Differences);
        Assert.True(result.IsMatch);
    }

    [Fact]
    public void Property_order_and_number_formatting_do_not_count()
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, """{"id":1,"total":10.50}"""), Json(200, """{ "total": 10.5, "id": 1 }"""));

        Assert.Empty(result.Differences);
    }

    [Fact]
    public void Different_status_is_reported()
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, "{}"), Json(201, "{}"));

        var difference = Assert.Single(result.Differences);
        Assert.Equal(new Difference(DifferenceKind.Status, "status", "200", "201"), difference);
        Assert.False(result.IsMatch);
    }

    [Fact]
    public void Different_value_is_reported_with_its_json_path()
    {
        var legacy = Json(200, """{"lines":[{"lineTotal":1.00},{"lineTotal":2.00}]}""");
        var @new = Json(200, """{"lines":[{"lineTotal":1.00},{"lineTotal":2.01}]}""");

        var difference = Assert.Single(ResponseComparer.Compare(GetInvoice, legacy, @new).Differences);

        Assert.Equal(new Difference(DifferenceKind.Body, "$.lines[1].lineTotal", "2.00", "2.01"), difference);
    }

    [Fact]
    public void Missing_and_extra_properties_are_reported()
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, """{"a":1,"b":2}"""), Json(200, """{"a":1,"c":3}"""));

        Assert.Equal(
            [
                new Difference(DifferenceKind.Body, "$.b", "2", "<missing>"),
                new Difference(DifferenceKind.Body, "$.c", "<missing>", "3"),
            ],
            result.Differences);
    }

    [Fact]
    public void Property_names_are_case_sensitive()
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, """{"paidAt":null}"""), Json(200, """{"PaidAt":null}"""));

        Assert.Equal(2, result.Differences.Count);
    }

    [Fact]
    public void Different_array_length_is_reported()
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, "[1,2,3]"), Json(200, "[1,2]"));

        Assert.Equal([new Difference(DifferenceKind.Body, "$.length", "3", "2")], result.Differences);
    }

    [Fact]
    public void Array_order_counts()
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, "[1,2]"), Json(200, "[2,1]"));

        Assert.Equal(2, result.Differences.Count);
    }

    [Theory]
    [InlineData("null", "\"\"")]
    [InlineData("1", "\"1\"")]
    [InlineData("true", "false")]
    [InlineData("{}", "[]")]
    [InlineData("\"Open\"", "\"open\"")]
    public void Different_json_types_and_scalars_are_reported(string legacyValue, string newValue)
    {
        var result = ResponseComparer.Compare(GetInvoice, Json(200, $$"""{"value":{{legacyValue}}}"""), Json(200, $$"""{"value":{{newValue}}}"""));

        var difference = Assert.Single(result.Differences);
        Assert.Equal("$.value", difference.Location);
    }

    [Fact]
    public void Bodies_that_are_not_json_are_compared_as_bytes()
    {
        var same = ResponseComparer.Compare(GetInvoice, Text(200, "hello"), Text(200, "hello"));
        var different = ResponseComparer.Compare(GetInvoice, Text(200, "hello"), Text(200, "bye"));

        Assert.Empty(same.Differences);
        Assert.Equal([new Difference(DifferenceKind.Body, "$", "hello", "bye")], different.Differences);
    }

    [Fact]
    public void Empty_body_against_json_body_is_reported()
    {
        var result = ResponseComparer.Compare(GetInvoice, Text(200, ""), Text(200, "{}"));

        Assert.Equal([new Difference(DifferenceKind.Body, "$", "<empty>", "{}")], result.Differences);
    }

    [Fact]
    public void Compared_headers_must_match_and_other_headers_are_ignored()
    {
        var legacy = new ResponseSnapshot(201, Headers(("Content-Type", "application/json"), ("Location", "/api/invoices/1"), ("Server", "old")), "{}"u8.ToArray());
        var @new = new ResponseSnapshot(201, Headers(("Content-Type", "application/json"), ("Location", "/api/invoices/2"), ("Server", "new")), "{}"u8.ToArray());

        var result = ResponseComparer.Compare(new RequestInfo("POST", "/api/invoices"), legacy, @new);

        Assert.Equal([new Difference(DifferenceKind.Header, "Location", "/api/invoices/1", "/api/invoices/2")], result.Differences);
    }

    [Fact]
    public void Content_type_ignores_case_and_spaces()
    {
        var legacy = new ResponseSnapshot(200, Headers(("Content-Type", "application/json; charset=utf-8")), "{}"u8.ToArray());
        var @new = new ResponseSnapshot(200, Headers(("content-type", "Application/JSON;charset=UTF-8")), "{}"u8.ToArray());

        Assert.Empty(ResponseComparer.Compare(GetInvoice, legacy, @new).Differences);
    }

    [Fact]
    public void A_header_on_one_side_only_is_reported()
    {
        var legacy = new ResponseSnapshot(404, Headers(), ReadOnlyMemory<byte>.Empty);
        var @new = new ResponseSnapshot(404, Headers(("Location", "/x")), ReadOnlyMemory<byte>.Empty);

        Assert.Equal([new Difference(DifferenceKind.Header, "Location", "<missing>", "/x")], ResponseComparer.Compare(GetInvoice, legacy, @new).Differences);
    }

    [Fact]
    public void Volatile_fields_are_skipped_only_when_asked()
    {
        var legacy = new ResponseSnapshot(201, Headers(("Location", "/api/invoices/1")), """{"id":1,"number":"INV-000001","createdAt":"a","paidAt":null,"total":5,"lines":[{"id":7}]}"""u8.ToArray());
        var @new = new ResponseSnapshot(201, Headers(("Location", "/api/invoices/2")), """{"id":2,"number":"INV-000002","createdAt":"b","paidAt":"c","total":5,"lines":[{"id":8}]}"""u8.ToArray());
        var request = new RequestInfo("POST", "/api/invoices");

        Assert.Empty(ResponseComparer.Compare(request, legacy, @new, ignoreVolatile: true).Differences);
        Assert.Equal(6, ResponseComparer.Compare(request, legacy, @new).Differences.Count);
    }

    [Fact]
    public void At_most_twenty_differences_are_returned()
    {
        var legacy = Json(200, "[" + string.Join(",", Enumerable.Range(0, 100)) + "]");
        var @new = Json(200, "[" + string.Join(",", Enumerable.Range(1, 100)) + "]");

        Assert.Equal(ResponseComparer.MaxDifferences, ResponseComparer.Compare(GetInvoice, legacy, @new).Differences.Count);
    }

    [Fact]
    public void Long_values_are_shortened()
    {
        var legacy = Json(200, $$"""{"text":"{{new string('a', 1000)}}"}""");
        var @new = Json(200, """{"text":"b"}""");

        var difference = Assert.Single(ResponseComparer.Compare(GetInvoice, legacy, @new).Differences);

        Assert.Equal(201, difference.Legacy!.Length);
    }

    internal static ResponseSnapshot Json(int status, string body, string contentType = "application/json; charset=utf-8")
    {
        return new ResponseSnapshot(status, Headers(("Content-Type", contentType)), Encoding.UTF8.GetBytes(body));
    }

    private static ResponseSnapshot Text(int status, string body)
    {
        return new ResponseSnapshot(status, Headers(("Content-Type", "text/plain")), Encoding.UTF8.GetBytes(body));
    }

    private static Dictionary<string, string> Headers(params (string Name, string Value)[] headers)
    {
        return headers.ToDictionary(h => h.Name, h => h.Value);
    }
}
