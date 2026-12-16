using System.Net.Http.Json;
using System.Text;
using Gateway.Comparison;
using Strangler.IntegrationTests.Fixtures;

namespace Strangler.IntegrationTests.Parity;

/// <summary>Sends the same request to the legacy application and to the new service and compares the two responses.</summary>
public sealed class ParityRunner(BillingStack stack)
{
    public sealed record Outcome(ComparisonResult Result, HttpResponseMessage Legacy, HttpResponseMessage New);

    public Task<Outcome> GetAsync(string path)
    {
        return SendAsync(HttpMethod.Get, path, path, () => null, ignoreVolatile: false);
    }

    /// <summary>Posts JSON to both sides. Each side writes its own row, so volatile fields are skipped.</summary>
    public Task<Outcome> PostJsonAsync(string path, object body)
    {
        return SendAsync(HttpMethod.Post, path, path, () => JsonContent.Create(body), ignoreVolatile: true);
    }

    public Task<Outcome> PostRawAsync(string path, string body, string contentType)
    {
        return SendAsync(HttpMethod.Post, path, path, () => new StringContent(body, Encoding.UTF8, contentType), ignoreVolatile: true);
    }

    /// <summary>Posts without a body to two different rows, one per side.</summary>
    public Task<Outcome> PostAsync(string legacyPath, string newPath)
    {
        return SendAsync(HttpMethod.Post, legacyPath, newPath, () => null, ignoreVolatile: true);
    }

    private async Task<Outcome> SendAsync(HttpMethod method, string legacyPath, string newPath, Func<HttpContent?> content, bool ignoreVolatile)
    {
        using var legacyRequest = new HttpRequestMessage(method, legacyPath) { Content = content() };
        using var newRequest = new HttpRequestMessage(method, newPath) { Content = content() };

        var legacy = await stack.Legacy.SendAsync(legacyRequest, TestContext.Current.CancellationToken);
        var @new = await stack.Invoices.SendAsync(newRequest, TestContext.Current.CancellationToken);

        var result = ResponseComparer.Compare(
            new RequestInfo(method.Method, legacyPath.Split('?')[0], legacyPath.Contains('?') ? legacyPath[legacyPath.IndexOf('?')..] : string.Empty),
            await Http.SnapshotAsync(legacy),
            await Http.SnapshotAsync(@new),
            ignoreVolatile);

        return new Outcome(result, legacy, @new);
    }
}

public static class ParityAssert
{
    /// <summary>The two responses must be equal, with no accepted difference either.</summary>
    public static void Same(ParityRunner.Outcome outcome, int expectedStatus)
    {
        Assert.True(outcome.Result.Differences.Count == 0, Describe(outcome.Result));
        Assert.Equal(expectedStatus, (int)outcome.Legacy.StatusCode);
    }

    /// <summary>The two responses may differ only by the named accepted rule, and that rule must be used.</summary>
    public static void SameExceptFor(ParityRunner.Outcome outcome, string rule, int expectedLegacyStatus, int expectedNewStatus)
    {
        Assert.True(outcome.Result.IsMatch, Describe(outcome.Result));
        Assert.NotEmpty(outcome.Result.Differences);
        Assert.All(outcome.Result.Differences, difference => Assert.Equal(rule, difference.AcceptedBy));
        Assert.Equal(expectedLegacyStatus, (int)outcome.Legacy.StatusCode);
        Assert.Equal(expectedNewStatus, (int)outcome.New.StatusCode);
    }

    private static string Describe(ComparisonResult result)
    {
        return "Differences: " + string.Join("; ", result.Differences.Select(d => $"{d.Kind} {d.Location} legacy={d.Legacy} new={d.New} accepted={d.AcceptedBy}"));
    }
}
