using Gateway.Shadow;

namespace Strangler.UnitTests;

public class CaptureStreamTests
{
    [Fact]
    public async Task Writes_reach_the_client_and_the_copy()
    {
        using var client = new MemoryStream();
        await using var capture = new CaptureStream(client, limit: 100);

        await capture.WriteAsync(new byte[] { 1, 2, 3 }, TestContext.Current.CancellationToken);
        capture.Write([4, 5], 0, 2);
        await capture.WriteAsync([6], 0, 1, TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3, 4, 5, 6], client.ToArray());
        Assert.Equal([1, 2, 3, 4, 5, 6], capture.ToArray());
        Assert.False(capture.Overflowed);
    }

    [Fact]
    public async Task A_response_over_the_limit_still_reaches_the_client_but_the_copy_is_marked()
    {
        using var client = new MemoryStream();
        await using var capture = new CaptureStream(client, limit: 4);

        await capture.WriteAsync(new byte[] { 1, 2, 3 }, TestContext.Current.CancellationToken);
        await capture.WriteAsync(new byte[] { 4, 5 }, TestContext.Current.CancellationToken);
        await capture.WriteAsync(new byte[] { 6 }, TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3, 4, 5, 6], client.ToArray());
        Assert.True(capture.Overflowed);
    }

    [Fact]
    public async Task A_response_of_exactly_the_limit_is_kept()
    {
        using var client = new MemoryStream();
        await using var capture = new CaptureStream(client, limit: 3);

        await capture.WriteAsync(new byte[] { 1, 2, 3 }, TestContext.Current.CancellationToken);

        Assert.False(capture.Overflowed);
        Assert.Equal([1, 2, 3], capture.ToArray());
    }
}
