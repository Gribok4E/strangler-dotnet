using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Strangler.IntegrationTests.Fixtures;

public sealed record ReceivedRequest(string Method, string PathAndQuery, string Body, IReadOnlyDictionary<string, string> Headers);

/// <summary>A small HTTP server on a free local port that stands in for the legacy application or the new service.</summary>
public sealed class StubUpstream : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentQueue<ReceivedRequest> _received = new();

    private StubUpstream(WebApplication app)
    {
        _app = app;
    }

    public string Address => _app.Urls.First();

    public IReadOnlyList<ReceivedRequest> Received => [.. _received];

    /// <summary>Decides the answer. It can be replaced while the stub runs.</summary>
    public Func<HttpContext, Task> Handler { get; set; } = context => JsonAsync(context, 200, "{}");

    public static async Task<StubUpstream> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        var stub = new StubUpstream(app);
        app.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body);
            stub._received.Enqueue(new ReceivedRequest(
                context.Request.Method,
                context.Request.Path + context.Request.QueryString,
                await reader.ReadToEndAsync(context.RequestAborted),
                context.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase)));
            await stub.Handler(context);
        });
        await app.StartAsync();
        return stub;
    }

    public static Task JsonAsync(HttpContext context, int status, string body, string contentType = "application/json; charset=utf-8")
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = contentType;
        return context.Response.WriteAsync(body);
    }

    public void AnswerJson(int status, string body, string contentType = "application/json; charset=utf-8")
    {
        Handler = context => JsonAsync(context, status, body, contentType);
    }

    public Task StopAsync()
    {
        return _app.StopAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
    }
}
