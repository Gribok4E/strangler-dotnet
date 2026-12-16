namespace Gateway.Routing;

public enum RouteMode
{
    /// <summary>The legacy application answers.</summary>
    Legacy,

    /// <summary>The legacy application answers. A copy of each GET also goes to the new service and the two responses are compared.</summary>
    Shadow,

    /// <summary>The new service answers the share of requests set by <see cref="RouteSwitch.NewPercent"/>.</summary>
    New,
}

/// <summary>The switch of one proxy route.</summary>
public sealed class RouteSwitch
{
    public RouteMode Mode { get; set; } = RouteMode.Legacy;

    /// <summary>Share of requests, 0 to 100, that the new service answers in <see cref="RouteMode.New"/>.</summary>
    public int NewPercent { get; set; } = 100;

    /// <summary>Id of the proxy cluster of the new service.</summary>
    public string NewCluster { get; set; } = string.Empty;
}

/// <summary>Section <c>Strangler</c>: one switch per proxy route id. A route without a switch stays on legacy.</summary>
public sealed class StranglerOptions
{
    public const string SectionName = "Strangler";

    public Dictionary<string, RouteSwitch> Routes { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Request header that keeps one client on one side during a percentage rollout.</summary>
    public string StickyHeader { get; set; } = "X-Client-Id";
}
