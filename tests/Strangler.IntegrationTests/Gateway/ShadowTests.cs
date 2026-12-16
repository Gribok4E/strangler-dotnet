using System.Net;
using Gateway.Shadow;
using Microsoft.Extensions.Logging;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Gateway;

public class ShadowTests : GatewayTestBase
{
    private const string Invoice = """{"id":1,"total":417.60,"lines":[{"lineNo":1,"lineTotal":299.00}]}""";

    [Fact]
    public async Task The_client_gets_the_legacy_answer_and_the_new_service_gets_a_marked_copy()
    {
        LegacyStub.AnswerJson(200, Invoice);
        NewStub.AnswerJson(200, Invoice);
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/invoices/1?expand=lines");
        request.Headers.Add("Accept", "application/json");

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal("legacy", response.Headers.GetValues(ServedBy).Single());
        Assert.Equal(Invoice, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var copy = Assert.Single(NewStub.Received);
        Assert.Equal("GET", copy.Method);
        Assert.Equal("/api/invoices/1?expand=lines", copy.PathAndQuery);
        Assert.Equal("true", copy.Headers[ShadowWorker.ShadowHeader]);
        Assert.Equal("application/json", copy.Headers["Accept"]);
        Assert.False(LegacyStub.Received.Single().Headers.ContainsKey(ShadowWorker.ShadowHeader));
        Assert.Equal(1, shadow.GetProperty("matched").GetInt64());
        Assert.DoesNotContain(gateway.Logs.Lines, line => line.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task A_body_difference_is_logged_as_a_warning_with_its_path_and_both_values()
    {
        LegacyStub.AnswerJson(200, Invoice);
        NewStub.AnswerJson(200, """{"id":1,"total":417.61,"lines":[{"lineNo":1,"lineTotal":299.01}]}""");
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal(Invoice, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, shadow.GetProperty("mismatched").GetInt64());
        var warnings = gateway.Logs.Lines.Where(line => line.Level == LogLevel.Warning).Select(line => line.Message).ToList();
        Assert.Equal(
            [
                "Shadow difference on GET /api/invoices/1 [invoices-read]: Body $.total legacy=417.60 new=417.61",
                "Shadow difference on GET /api/invoices/1 [invoices-read]: Body $.lines[0].lineTotal legacy=299.00 new=299.01",
            ],
            warnings);
    }

    [Fact]
    public async Task Status_and_header_differences_are_logged()
    {
        LegacyStub.AnswerJson(200, "[]");
        NewStub.AnswerJson(204, "", "text/plain");
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        await gateway.WaitForShadowAsync(client, 1);

        var warnings = gateway.Logs.Lines.Where(line => line.Level == LogLevel.Warning).Select(line => line.Message).ToList();
        Assert.Contains(warnings, message => message.Contains("Status status legacy=200 new=204", StringComparison.Ordinal));
        Assert.Contains(warnings, message => message.Contains("Header Content-Type legacy=application/json;charset=utf-8 new=text/plain", StringComparison.Ordinal));
        Assert.Contains(warnings, message => message.Contains("Body $ legacy=[] new=<empty>", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_accepted_difference_is_logged_as_information_with_its_rule()
    {
        LegacyStub.AnswerJson(404, """{"error":"Invoice not found"}""");
        NewStub.AnswerJson(404, """{"title":"Invoice not found","status":404}""", "application/problem+json");
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices/9", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(1, shadow.GetProperty("acceptedDifferences").GetInt64());
        Assert.Equal(0, shadow.GetProperty("mismatched").GetInt64());
        Assert.DoesNotContain(gateway.Logs.Lines, line => line.Level >= LogLevel.Warning);
        Assert.Contains(
            gateway.Logs.Lines,
            line => line.Level == LogLevel.Information
                && line.Message == "Accepted shadow difference (error-body) on GET /api/invoices/9 [invoices-read]: Header Content-Type, Body $.error, Body $.title, Body $.status");
    }

    [Fact]
    public async Task A_400_of_the_new_service_for_a_valid_list_request_is_a_mismatch()
    {
        LegacyStub.AnswerJson(200, "[]");
        NewStub.AnswerJson(400, """{"title":"Bad","status":400}""", "application/problem+json");
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices?customerId=1", TestContext.Current.CancellationToken);
        await client.GetAsync("/api/invoices?customerId=abc", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 2);

        Assert.Equal(1, shadow.GetProperty("mismatched").GetInt64());
        Assert.Equal(1, shadow.GetProperty("acceptedDifferences").GetInt64());
    }

    [Fact]
    public async Task Values_can_be_kept_out_of_the_log()
    {
        LegacyStub.AnswerJson(200, """{"customerName":"Secret Name"}""");
        NewStub.AnswerJson(200, """{"customerName":"Other Name"}""");
        var gateway = ShadowGateway().With("Shadow:LogValues", "false");
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        await gateway.WaitForShadowAsync(client, 1);

        var warning = Assert.Single(gateway.Logs.Lines, line => line.Level == LogLevel.Warning);
        Assert.Equal("Shadow difference on GET /api/invoices/1 [invoices-read]: Body $.customerName legacy=<hidden> new=<hidden>", warning.Message);
    }

    [Fact]
    public async Task Line_breaks_in_response_values_cannot_forge_log_lines()
    {
        LegacyStub.AnswerJson(200, "plain\nwarn: forged line", "text/plain");
        NewStub.AnswerJson(200, "other", "text/plain");
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        await gateway.WaitForShadowAsync(client, 1);

        var warning = Assert.Single(gateway.Logs.Lines, line => line.Level == LogLevel.Warning);
        Assert.DoesNotContain('\n', warning.Message);
    }

    [Fact]
    public async Task Line_breaks_in_the_path_and_in_property_names_cannot_forge_log_lines()
    {
        LegacyStub.AnswerJson(200, """{"a\nwarn: forged":1}""");
        NewStub.AnswerJson(200, "{}");
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices/x%0Awarn:%20forged", TestContext.Current.CancellationToken);
        await gateway.WaitForShadowAsync(client, 1);

        var warning = Assert.Single(gateway.Logs.Lines, line => line.Level == LogLevel.Warning);
        Assert.DoesNotContain('\n', warning.Message);
        Assert.Contains("$.a warn: forged", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_log_names_the_query_string_of_the_request()
    {
        LegacyStub.AnswerJson(200, "[1]");
        NewStub.AnswerJson(200, "[2]");
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices?customerId=7&status=Open", TestContext.Current.CancellationToken);
        await gateway.WaitForShadowAsync(client, 1);

        var warning = Assert.Single(gateway.Logs.Lines, line => line.Level == LogLevel.Warning);
        Assert.Equal("Shadow difference on GET /api/invoices?customerId=7&status=Open [invoices-read]: Body $[0] legacy=1 new=2", warning.Message);
    }

    [Fact]
    public async Task An_encoded_legacy_response_is_not_compared()
    {
        LegacyStub.Handler = context =>
        {
            context.Response.Headers.ContentEncoding = "gzip";
            return StubUpstream.JsonAsync(context, 200, "not really gzip");
        };
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal(1, shadow.GetProperty("skipped").GetInt64());
        Assert.Empty(NewStub.Received);
    }

    [Fact]
    public async Task A_redirect_of_the_new_service_is_compared_and_not_followed()
    {
        NewStub.Handler = context =>
        {
            context.Response.Redirect("/api/invoices/2");
            return Task.CompletedTask;
        };
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal(1, shadow.GetProperty("mismatched").GetInt64());
        Assert.Single(NewStub.Received);
        Assert.Contains(gateway.Logs.Lines, line => line.Message.Contains("Status status legacy=200 new=302", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Writes_are_never_copied()
    {
        var gateway = Gateway().WithRoute(GatewayApp.ReadRoute, "Shadow").WithRoute(GatewayApp.WriteRoute, "Shadow");
        using var client = gateway.CreateClient();

        var write = await client.PostAsync("/api/invoices/1/pay", null, TestContext.Current.CancellationToken);
        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal("legacy", write.Headers.GetValues(ServedBy).Single());
        Assert.Equal(["GET"], NewStub.Received.Select(request => request.Method));
        Assert.Equal(2, LegacyStub.Received.Count);
    }

    [Fact]
    public async Task The_client_does_not_wait_for_the_new_service()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        NewStub.Handler = async context =>
        {
            await release.Task;
            await StubUpstream.JsonAsync(context, 200, """{"from":"legacy"}""");
        };
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var finishedBeforeRelease = (await gateway.StatusAsync(client)).GetProperty("shadow").GetProperty("matched").GetInt64();
        release.SetResult();
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal("""{"from":"legacy"}""", body);
        Assert.Equal(0, finishedBeforeRelease);
        Assert.Equal(1, shadow.GetProperty("matched").GetInt64());
    }

    [Fact]
    public async Task New_service_down_does_not_change_the_answer_and_is_logged_once()
    {
        await NewStub.StopAsync();
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, shadow.GetProperty("failed").GetInt64());
        var warning = Assert.Single(gateway.Logs.Lines, line => line.Level >= LogLevel.Warning);
        Assert.StartsWith("Shadow call failed on GET /api/invoices/1 [invoices-read]:", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_service_that_is_too_slow_counts_as_failed()
    {
        NewStub.Handler = context => Task.Delay(TimeSpan.FromSeconds(30), context.RequestAborted);
        var gateway = ShadowGateway().With("Shadow:TimeoutSeconds", "1");
        using var client = gateway.CreateClient();

        await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal(1, shadow.GetProperty("failed").GetInt64());
        var warning = Assert.Single(gateway.Logs.Lines, line => line.Level >= LogLevel.Warning);
        Assert.EndsWith("no answer in 1 s", warning.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_response_over_the_size_limit_reaches_the_client_but_is_not_compared(bool legacyIsLarge, bool newIsLarge)
    {
        var large = "\"" + new string('x', 5000) + "\"";
        LegacyStub.AnswerJson(200, legacyIsLarge ? large : "\"small\"");
        NewStub.AnswerJson(200, newIsLarge ? large : "\"small\"");
        var gateway = ShadowGateway().With("Shadow:MaxBodyBytes", "1024");
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices", TestContext.Current.CancellationToken);
        var shadow = await gateway.WaitForShadowAsync(client, 1);

        Assert.Equal(legacyIsLarge ? large : "\"small\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, shadow.GetProperty("skipped").GetInt64());
        Assert.Contains(gateway.Logs.Lines, line => line.Level == LogLevel.Warning && line.Message.StartsWith("Shadow comparison skipped", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_full_queue_drops_comparisons_and_never_blocks_clients()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        NewStub.Handler = async context =>
        {
            await release.Task;
            await StubUpstream.JsonAsync(context, 200, """{"from":"legacy"}""");
        };
        var gateway = ShadowGateway().With("Shadow:QueueCapacity", "1").With("Shadow:Concurrency", "1");
        using var client = gateway.CreateClient();

        for (var index = 0; index < 6; index++)
        {
            var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        release.SetResult();
        var shadow = await gateway.WaitForShadowAsync(client, 6);

        Assert.InRange(shadow.GetProperty("dropped").GetInt64(), 4, 5);
        Assert.InRange(shadow.GetProperty("matched").GetInt64(), 1, 2);
        Assert.Contains(gateway.Logs.Lines, line => line.Level == LogLevel.Warning && line.Message.StartsWith("Shadow queue is full", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Legacy_down_answers_502_and_nothing_is_compared()
    {
        await LegacyStub.StopAsync();
        var gateway = ShadowGateway();
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var status = await gateway.StatusAsync(client);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Empty(NewStub.Received);
        Assert.Equal(0, status.GetProperty("shadow").EnumerateObject().Sum(counter => counter.Value.GetInt64()));
    }

    private GatewayApp ShadowGateway()
    {
        return Gateway().WithRoute(GatewayApp.ReadRoute, "Shadow");
    }
}
