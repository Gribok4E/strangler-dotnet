namespace Gateway.Routing;

public static class StranglerOptionsValidator
{
    /// <summary>Returns the problems of the options. An empty list means the options are valid.</summary>
    /// <param name="options">The options to check.</param>
    /// <param name="routeIds">Route ids of the proxy configuration.</param>
    /// <param name="clusterIds">Cluster ids of the proxy configuration.</param>
    public static IReadOnlyList<string> Validate(StranglerOptions options, IReadOnlySet<string> routeIds, IReadOnlySet<string> clusterIds)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.StickyHeader))
        {
            errors.Add("Strangler:StickyHeader must not be empty.");
        }

        foreach (var (routeId, routeSwitch) in options.Routes)
        {
            var prefix = $"Strangler:Routes:{routeId}";
            if (!routeIds.Contains(routeId))
            {
                errors.Add($"{prefix} does not match a route in ReverseProxy:Routes.");
            }

            if (routeSwitch.NewPercent is < 0 or > 100)
            {
                errors.Add($"{prefix}:NewPercent must be between 0 and 100.");
            }

            if (routeSwitch.Mode != RouteMode.Legacy && string.IsNullOrWhiteSpace(routeSwitch.NewCluster))
            {
                errors.Add($"{prefix}:NewCluster is required for mode {routeSwitch.Mode}.");
            }

            if (!string.IsNullOrWhiteSpace(routeSwitch.NewCluster) && !clusterIds.Contains(routeSwitch.NewCluster))
            {
                errors.Add($"{prefix}:NewCluster does not match a cluster in ReverseProxy:Clusters.");
            }
        }

        return errors;
    }
}
