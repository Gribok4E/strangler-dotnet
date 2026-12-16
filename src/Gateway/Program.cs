using Gateway.Routing;
using Gateway.Shadow;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(SwitchFile.AddTo(builder.Configuration, builder.Environment));
builder.Services.AddSingleton<RouteTable>();

builder.Services.AddOptions<ShadowOptions>()
    .BindConfiguration(ShadowOptions.SectionName)
    .ValidateDataAnnotations()
    .Validate(
        options => (long)options.QueueCapacity * options.MaxBodyBytes <= ShadowOptions.MaxQueuedBytes,
        $"Shadow:QueueCapacity times Shadow:MaxBodyBytes must not be over {ShadowOptions.MaxQueuedBytes} bytes.")
    .ValidateOnStart();
builder.Services.AddSingleton<ShadowQueue>();
builder.Services.AddSingleton<ShadowStats>();
builder.Services.AddHostedService<ShadowWorker>();
builder.Services.AddHttpClient(ShadowWorker.HttpClientName)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });

builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));
builder.Services.AddHealthChecks();

var app = builder.Build();

var routes = app.Services.GetRequiredService<RouteTable>();

app.MapHealthChecks("/health/live");
app.MapGet("/_strangler/status", (ShadowStats stats) => new
{
    routes = routes.Current.Routes.ToDictionary(
        route => route.Key,
        route => new { mode = route.Value.Mode.ToString(), newPercent = route.Value.NewPercent, newCluster = route.Value.NewCluster }),
    shadow = stats.Snapshot(),
});

app.MapReverseProxy(proxy =>
{
    proxy.UseMiddleware<StranglerMiddleware>();
    proxy.UseLoadBalancing();
    proxy.UsePassiveHealthChecks();
});

app.Run();
