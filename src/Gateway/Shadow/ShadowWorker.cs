using Gateway.Comparison;
using Microsoft.Extensions.Options;
using Yarp.ReverseProxy;

namespace Gateway.Shadow;

/// <summary>Repeats shadowed requests on the new service, compares the responses and logs every difference.</summary>
public sealed class ShadowWorker(
    ShadowQueue queue,
    ShadowStats stats,
    IProxyStateLookup proxyState,
    IHttpClientFactory httpClientFactory,
    IOptions<ShadowOptions> options,
    ILogger<ShadowWorker> logger) : BackgroundService
{
    public const string HttpClientName = "shadow";
    public const string ShadowHeader = "X-Shadow-Request";

    private readonly ShadowOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = _options.Concurrency, CancellationToken = stoppingToken };
        try
        {
            await Parallel.ForEachAsync(queue.Reader.ReadAllAsync(stoppingToken), parallel, async (job, _) => await ProcessAsync(job, stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogDebug("Shadow worker stopped");
        }
    }

    private async Task ProcessAsync(ShadowJob job, CancellationToken stoppingToken)
    {
        try
        {
            var response = await CallNewServiceAsync(job, stoppingToken);
            if (response is null)
            {
                logger.LogWarning(
                    "Shadow comparison skipped on {Method} {Path} [{RouteId}]: the new response is larger than {MaxBodyBytes} bytes",
                    job.Request.Method,
                    LogText.Clean(job.PathAndQuery),
                    job.RouteId,
                    _options.MaxBodyBytes);
                stats.CountSkipped();
                return;
            }

            Report(job, ResponseComparer.Compare(job.Request, job.Legacy, response));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Shadow call failed on {Method} {Path} [{RouteId}]: {Reason}",
                job.Request.Method,
                LogText.Clean(job.PathAndQuery),
                job.RouteId,
                exception is OperationCanceledException ? $"no answer in {_options.TimeoutSeconds} s" : LogText.Clean(exception.Message));
            stats.CountFailed();
        }
    }

    private async Task<ResponseSnapshot?> CallNewServiceAsync(ShadowJob job, CancellationToken stoppingToken)
    {
        if (!proxyState.TryGetCluster(job.NewCluster, out var cluster)
            || cluster.Destinations.Values.FirstOrDefault()?.Model.Config.Address is not { } address)
        {
            throw new InvalidOperationException($"cluster '{job.NewCluster}' has no destination");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));

        using var request = new HttpRequestMessage(HttpMethod.Get, address.TrimEnd('/') + job.PathAndQuery);
        request.Headers.TryAddWithoutValidation(ShadowHeader, "true");
        if (job.Accept is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept", job.Accept);
        }

        using var client = httpClientFactory.CreateClient(HttpClientName);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);

        var body = await ReadBodyAsync(response, timeout.Token);
        if (body is null)
        {
            return null;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in KnownDifferences.ComparedHeaders)
        {
            if (response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values))
            {
                headers[name] = string.Join(",", values);
            }
        }

        return new ResponseSnapshot((int)response.StatusCode, headers, body);
    }

    private async Task<byte[]?> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var copy = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (copy.Length + read > _options.MaxBodyBytes)
            {
                return null;
            }

            copy.Write(buffer, 0, read);
        }

        return copy.ToArray();
    }

    private void Report(ShadowJob job, ComparisonResult result)
    {
        if (result.Differences.Count == 0)
        {
            logger.LogDebug("Shadow match on {Method} {Path} [{RouteId}]", job.Request.Method, LogText.Clean(job.PathAndQuery), job.RouteId);
            stats.CountMatched();
            return;
        }

        foreach (var accepted in result.Accepted.GroupBy(difference => difference.AcceptedBy))
        {
            logger.LogInformation(
                "Accepted shadow difference ({Rule}) on {Method} {Path} [{RouteId}]: {Locations}",
                accepted.Key,
                job.Request.Method,
                LogText.Clean(job.PathAndQuery),
                job.RouteId,
                LogText.Clean(string.Join(", ", accepted.Select(difference => $"{difference.Kind} {difference.Location}"))));
        }

        foreach (var difference in result.Unexpected)
        {
            logger.LogWarning(
                "Shadow difference on {Method} {Path} [{RouteId}]: {Kind} {Location} legacy={Legacy} new={New}",
                job.Request.Method,
                LogText.Clean(job.PathAndQuery),
                job.RouteId,
                difference.Kind,
                LogText.Clean(difference.Location),
                _options.LogValues ? LogText.Clean(difference.Legacy) : "<hidden>",
                _options.LogValues ? LogText.Clean(difference.New) : "<hidden>");
        }

        if (result.IsMatch)
        {
            stats.CountAcceptedDifferences();
        }
        else
        {
            stats.CountMismatched();
        }
    }
}
