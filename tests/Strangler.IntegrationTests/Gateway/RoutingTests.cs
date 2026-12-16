using System.Net;
using System.Text;
using Gateway.Routing;
using Microsoft.Extensions.Logging;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Gateway;

public class RoutingTests : GatewayTestBase
{
    [Fact]
    public async Task Legacy_mode_sends_reads_and_writes_to_legacy()
    {
        using var client = Gateway().WithRoute(GatewayApp.ReadRoute, "Legacy").WithRoute(GatewayApp.WriteRoute, "Legacy").CreateClient();

        var read = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        var write = await client.PostAsync("/api/invoices/1/pay", null, TestContext.Current.CancellationToken);

        Assert.Equal("legacy", read.Headers.GetValues(ServedBy).Single());
        Assert.Equal("legacy", write.Headers.GetValues(ServedBy).Single());
        Assert.Equal("""{"from":"legacy"}""", await read.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, LegacyStub.Received.Count);
        Assert.Empty(NewStub.Received);
    }

    [Fact]
    public async Task A_route_without_a_switch_stays_on_legacy()
    {
        using var client = Gateway().WithRoute(GatewayApp.ReadRoute, "New").WithRoute(GatewayApp.WriteRoute, "New").CreateClient();

        var response = await client.GetAsync("/api/customers", TestContext.Current.CancellationToken);

        Assert.Equal("legacy", response.Headers.GetValues(ServedBy).Single());
        Assert.Equal("/api/customers", Assert.Single(LegacyStub.Received).PathAndQuery);
        Assert.Empty(NewStub.Received);
    }

    [Fact]
    public async Task New_mode_sends_the_whole_request_to_the_new_service()
    {
        NewStub.Handler = context =>
        {
            context.Response.Headers.Location = "/api/invoices/77";
            return StubUpstream.JsonAsync(context, 201, """{"id":77}""");
        };
        using var client = Gateway().WithRoute(GatewayApp.WriteRoute, "New").CreateClient();
        using var content = new StringContent("""{"customerId":1}""", Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/invoices?source=test", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("new", response.Headers.GetValues(ServedBy).Single());
        Assert.Equal("/api/invoices/77", response.Headers.Location?.OriginalString);
        Assert.Equal("""{"id":77}""", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var received = Assert.Single(NewStub.Received);
        Assert.Equal("POST", received.Method);
        Assert.Equal("/api/invoices?source=test", received.PathAndQuery);
        Assert.Equal("""{"customerId":1}""", received.Body);
        Assert.Empty(LegacyStub.Received);
    }

    [Fact]
    public async Task Read_and_write_routes_switch_separately()
    {
        using var client = Gateway().WithRoute(GatewayApp.ReadRoute, "New").WithRoute(GatewayApp.WriteRoute, "Legacy").CreateClient();

        var read = await client.GetAsync("/api/invoices", TestContext.Current.CancellationToken);
        var write = await client.PostAsync("/api/invoices", null, TestContext.Current.CancellationToken);

        Assert.Equal("new", read.Headers.GetValues(ServedBy).Single());
        Assert.Equal("legacy", write.Headers.GetValues(ServedBy).Single());
    }

    [Fact]
    public async Task New_mode_with_zero_percent_keeps_every_request_on_legacy()
    {
        using var client = Gateway().WithRoute(GatewayApp.ReadRoute, "New", newPercent: 0).CreateClient();

        for (var index = 0; index < 20; index++)
        {
            var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
            Assert.Equal("legacy", response.Headers.GetValues(ServedBy).Single());
        }

        Assert.Empty(NewStub.Received);
    }

    [Fact]
    public async Task A_percentage_rollout_keeps_each_client_on_one_side()
    {
        using var client = Gateway().WithRoute(GatewayApp.ReadRoute, "New", newPercent: 30).CreateClient();

        foreach (var clientId in Enumerable.Range(0, 40).Select(index => $"client-{index}"))
        {
            var expected = RolloutBucket.For(clientId) < 30 ? "new" : "legacy";
            for (var attempt = 0; attempt < 3; attempt++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "/api/invoices/1");
                request.Headers.Add("X-Client-Id", clientId);
                var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                Assert.Equal(expected, response.Headers.GetValues(ServedBy).Single());
            }
        }

        Assert.NotEmpty(NewStub.Received);
        Assert.NotEmpty(LegacyStub.Received);
    }

    [Fact]
    public async Task A_percentage_rollout_without_a_client_id_splits_the_traffic()
    {
        using var client = Gateway().WithRoute(GatewayApp.ReadRoute, "New", newPercent: 50).CreateClient();

        for (var index = 0; index < 200; index++)
        {
            await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);
        }

        Assert.InRange(NewStub.Received.Count, 60, 140);
        Assert.Equal(200, NewStub.Received.Count + LegacyStub.Received.Count);
    }

    [Fact]
    public async Task New_service_down_answers_502_and_does_not_fall_back()
    {
        await NewStub.StopAsync();
        var gateway = Gateway().WithRoute(GatewayApp.ReadRoute, "New");
        using var client = gateway.CreateClient();

        var response = await client.GetAsync("/api/invoices/1", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Empty(LegacyStub.Received);
        var problem = Assert.Single(gateway.Logs.Lines, line => line.Level >= LogLevel.Warning);
        Assert.False(problem.HasException);
        Assert.StartsWith("Proxy call to new failed on GET /api/invoices/1 [invoices-read]: Request", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_endpoint_shows_the_switches_and_is_not_proxied()
    {
        var gateway = Gateway().WithRoute(GatewayApp.ReadRoute, "New", newPercent: 25);
        using var client = gateway.CreateClient();

        var status = await gateway.StatusAsync(client);
        var live = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        var route = status.GetProperty("routes").GetProperty(GatewayApp.ReadRoute);
        Assert.Equal("New", route.GetProperty("mode").GetString());
        Assert.Equal(25, route.GetProperty("newPercent").GetInt32());
        Assert.Equal("Legacy", status.GetProperty("routes").GetProperty(GatewayApp.WriteRoute).GetProperty("mode").GetString());
        Assert.Equal(0, status.GetProperty("shadow").GetProperty("matched").GetInt64());
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Empty(LegacyStub.Received);
    }
}
