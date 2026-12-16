using System.Text;

namespace Gateway.Routing;

/// <summary>Puts a request into one of 100 buckets for the percentage rollout.</summary>
public static class RolloutBucket
{
    public const int Count = 100;

    /// <summary>Returns a bucket from 0 to 99. The same key always gives the same bucket; without a key the bucket is random.</summary>
    public static int For(string? stickyKey)
    {
        if (string.IsNullOrEmpty(stickyKey))
        {
            return Random.Shared.Next(Count);
        }

        var hash = 2166136261;
        foreach (var value in Encoding.UTF8.GetBytes(stickyKey))
        {
            hash = (hash ^ value) * 16777619;
        }

        return (int)(hash % Count);
    }
}
