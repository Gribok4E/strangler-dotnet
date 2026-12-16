using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Gateway;

/// <summary>Starts two stub upstreams per test. Each test builds its own gateway on top of them.</summary>
public abstract class GatewayTestBase : IAsyncLifetime
{
    protected const string ServedBy = "X-Served-By";

    private readonly List<GatewayApp> _gateways = [];

    protected StubUpstream LegacyStub { get; private set; } = null!;

    protected StubUpstream NewStub { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        LegacyStub = await StubUpstream.StartAsync();
        NewStub = await StubUpstream.StartAsync();
        LegacyStub.AnswerJson(200, """{"from":"legacy"}""");
        NewStub.AnswerJson(200, """{"from":"new"}""");
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var gateway in _gateways)
        {
            await gateway.DisposeAsync();
        }

        await LegacyStub.DisposeAsync();
        await NewStub.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected GatewayApp Gateway()
    {
        var gateway = new GatewayApp(LegacyStub.Address, NewStub.Address);
        _gateways.Add(gateway);
        return gateway;
    }
}
