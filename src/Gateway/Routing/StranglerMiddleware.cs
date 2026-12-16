using Gateway.Comparison;
using Gateway.Shadow;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy;
using Yarp.ReverseProxy.Forwarder;

namespace Gateway.Routing;

/// <summary>Proxy pipeline step that sends a request to legacy or to the new service by the switch of its route.</summary>
/// <remarks>Shadow mode copies only GET requests. A copied write would run twice on the shared database.</remarks>
public sealed class StranglerMiddleware(
    RequestDelegate next,
    RouteTable routes,
    IProxyStateLookup proxyState,
    ShadowQueue queue,
    ShadowStats stats,
    IOptions<ShadowOptions> shadowOptions,
    ILogger<StranglerMiddleware> logger)
{
    public const string ServedByHeader = "X-Served-By";
    public const string Legacy = "legacy";
    public const string New = "new";

    public async Task InvokeAsync(HttpContext context)
    {
        var routeId = context.GetReverseProxyFeature().Route.Config.RouteId;
        var switches = routes.Current;
        var routeSwitch = switches.Routes.GetValueOrDefault(routeId);

        switch (routeSwitch?.Mode)
        {
            case RouteMode.New when RolloutBucket.For(context.Request.Headers[switches.StickyHeader]) < routeSwitch.NewPercent:
                if (!proxyState.TryGetCluster(routeSwitch.NewCluster, out var cluster))
                {
                    logger.LogWarning("Cluster {Cluster} of route {RouteId} is not loaded, the request is answered with 503", routeSwitch.NewCluster, routeId);
                    context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                    return;
                }

                context.ReassignProxyRequest(cluster);
                context.Response.Headers[ServedByHeader] = New;
                await next(context);
                break;
            case RouteMode.Shadow when HttpMethods.IsGet(context.Request.Method):
                await ForwardWithShadowAsync(context, routeId, routeSwitch);
                break;
            default:
                context.Response.Headers[ServedByHeader] = Legacy;
                await next(context);
                break;
        }

        if (context.Features.Get<IForwarderErrorFeature>() is { } failure)
        {
            logger.LogWarning(
                "Proxy call to {Side} failed on {Method} {Path} [{RouteId}]: {Error} {Reason}",
                context.Response.Headers[ServedByHeader].ToString(),
                LogText.Clean(context.Request.Method),
                LogText.Clean(context.Request.Path),
                routeId,
                failure.Error,
                LogText.Clean(failure.Exception?.Message));
        }
    }

    private async Task ForwardWithShadowAsync(HttpContext context, string routeId, RouteSwitch routeSwitch)
    {
        context.Response.Headers[ServedByHeader] = Legacy;

        var clientBody = context.Response.Body;
        await using var capture = new CaptureStream(clientBody, shadowOptions.Value.MaxBodyBytes);
        context.Response.Body = capture;
        try
        {
            await next(context);
        }
        finally
        {
            context.Response.Body = clientBody;
        }

        if (context.Features.Get<IForwarderErrorFeature>() is not null)
        {
            return;
        }

        var request = new RequestInfo(context.Request.Method, context.Request.Path, context.Request.QueryString.Value ?? string.Empty);
        if (capture.Overflowed || context.Response.Headers.ContentEncoding.Count > 0)
        {
            stats.CountSkipped();
            logger.LogWarning(
                "Shadow comparison skipped on {Method} {Path} [{RouteId}]: the legacy response is encoded or larger than {MaxBodyBytes} bytes",
                LogText.Clean(request.Method),
                LogText.Clean(request.Path),
                routeId,
                shadowOptions.Value.MaxBodyBytes);
            return;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in KnownDifferences.ComparedHeaders)
        {
            if (context.Response.Headers.TryGetValue(name, out var value))
            {
                headers[name] = value.ToString();
            }
        }

        var job = new ShadowJob(
            routeId,
            routeSwitch.NewCluster,
            request,
            context.Request.Path + context.Request.QueryString,
            context.Request.Headers.Accept.Count > 0 ? context.Request.Headers.Accept.ToString() : null,
            new ResponseSnapshot(context.Response.StatusCode, headers, capture.ToArray()));

        if (!queue.TryEnqueue(job))
        {
            stats.CountDropped();
            logger.LogWarning("Shadow queue is full, comparison dropped on {Method} {Path} [{RouteId}]", LogText.Clean(request.Method), LogText.Clean(request.Path), routeId);
        }
    }
}
