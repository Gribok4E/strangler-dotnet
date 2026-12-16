namespace Gateway.Shadow;

public sealed record ShadowStatsSnapshot(long Matched, long AcceptedDifferences, long Mismatched, long Failed, long Skipped, long Dropped);

/// <summary>Counters of the shadow comparison since the gateway started.</summary>
public sealed class ShadowStats
{
    private long _matched;
    private long _acceptedDifferences;
    private long _mismatched;
    private long _failed;
    private long _skipped;
    private long _dropped;

    /// <summary>The responses were equal.</summary>
    public void CountMatched() => Interlocked.Increment(ref _matched);

    /// <summary>The responses differed only in accepted ways.</summary>
    public void CountAcceptedDifferences() => Interlocked.Increment(ref _acceptedDifferences);

    /// <summary>The responses had at least one difference that is not accepted.</summary>
    public void CountMismatched() => Interlocked.Increment(ref _mismatched);

    /// <summary>The call to the new service failed or timed out.</summary>
    public void CountFailed() => Interlocked.Increment(ref _failed);

    /// <summary>The response could not be compared, for example because it was too large.</summary>
    public void CountSkipped() => Interlocked.Increment(ref _skipped);

    /// <summary>The queue was full.</summary>
    public void CountDropped() => Interlocked.Increment(ref _dropped);

    public ShadowStatsSnapshot Snapshot()
    {
        return new ShadowStatsSnapshot(
            Interlocked.Read(ref _matched),
            Interlocked.Read(ref _acceptedDifferences),
            Interlocked.Read(ref _mismatched),
            Interlocked.Read(ref _failed),
            Interlocked.Read(ref _skipped),
            Interlocked.Read(ref _dropped));
    }
}
