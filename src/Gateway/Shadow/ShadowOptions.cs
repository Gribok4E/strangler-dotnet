using System.ComponentModel.DataAnnotations;

namespace Gateway.Shadow;

/// <summary>Section <c>Shadow</c>: limits of the background comparison.</summary>
public sealed class ShadowOptions
{
    public const string SectionName = "Shadow";

    /// <summary>Upper limit of <see cref="QueueCapacity"/> times <see cref="MaxBodyBytes"/>: the memory the waiting comparisons may hold.</summary>
    public const long MaxQueuedBytes = 256L * 1024 * 1024;

    /// <summary>Comparisons that may wait. When the queue is full, new ones are dropped and counted.</summary>
    [Range(1, 10_000)]
    public int QueueCapacity { get; set; } = 100;

    /// <summary>Comparisons that run at the same time.</summary>
    [Range(1, 32)]
    public int Concurrency { get; set; } = 4;

    /// <summary>Time limit of one call to the new service.</summary>
    [Range(1, 60)]
    public int TimeoutSeconds { get; set; } = 5;

    /// <summary>Largest response body that is compared. Larger responses are skipped and counted.</summary>
    [Range(1024, 10 * 1024 * 1024)]
    public int MaxBodyBytes { get; set; } = 1024 * 1024;

    /// <summary>When false, the log names where the responses differ but not the values.</summary>
    public bool LogValues { get; set; } = true;
}
