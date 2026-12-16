using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace Gateway.Shadow;

/// <summary>Bounded queue between the request path and <see cref="ShadowWorker"/>.</summary>
public sealed class ShadowQueue(IOptions<ShadowOptions> options)
{
    private readonly Channel<ShadowJob> _channel = Channel.CreateBounded<ShadowJob>(
        new BoundedChannelOptions(options.Value.QueueCapacity) { FullMode = BoundedChannelFullMode.Wait });

    public ChannelReader<ShadowJob> Reader => _channel.Reader;

    /// <summary>Adds a job without waiting. Returns false when the queue is full.</summary>
    public bool TryEnqueue(ShadowJob job)
    {
        return _channel.Writer.TryWrite(job);
    }
}
