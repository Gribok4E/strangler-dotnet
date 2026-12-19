using System.Globalization;

namespace Gateway.Routing;

/// <summary>Reads <see cref="StranglerOptions"/> from configuration and names every key and value it cannot read.</summary>
/// <remarks>A key with a typo or a value that is not exact is an error. The default of a switch must never be a guess.</remarks>
public static class StranglerOptionsReader
{
    private static readonly string[] SectionKeys = [nameof(StranglerOptions.Routes), nameof(StranglerOptions.StickyHeader), "SwitchFile"];
    private static readonly string[] RouteKeys = [nameof(RouteSwitch.Mode), nameof(RouteSwitch.NewPercent), nameof(RouteSwitch.NewCluster)];

    public static StranglerOptions Read(IConfiguration section, List<string> errors)
    {
        var options = new StranglerOptions();
        CheckKeys(section, SectionKeys, StranglerOptions.SectionName, errors);

        if (section.GetSection(nameof(StranglerOptions.Routes)).Value is { Length: > 0 } routesValue)
        {
            errors.Add($"{StranglerOptions.SectionName}:{nameof(StranglerOptions.Routes)} must be an object, not the value '{routesValue}'.");
        }

        if (section[nameof(StranglerOptions.StickyHeader)] is { } stickyHeader)
        {
            options.StickyHeader = stickyHeader;
        }

        foreach (var route in section.GetSection(nameof(StranglerOptions.Routes)).GetChildren())
        {
            var prefix = $"{StranglerOptions.SectionName}:{nameof(StranglerOptions.Routes)}:{route.Key}";
            var routeSwitch = new RouteSwitch { NewCluster = route[nameof(RouteSwitch.NewCluster)] ?? string.Empty };
            if (!string.IsNullOrEmpty(route.Value))
            {
                errors.Add($"{prefix} must be an object with Mode, NewPercent and NewCluster, not the value '{route.Value}'.");
            }

            CheckKeys(route, RouteKeys, prefix, errors);

            if (route[nameof(RouteSwitch.Mode)] is { } mode)
            {
                if (Enum.GetValues<RouteMode>().Where(value => string.Equals(value.ToString(), mode, StringComparison.OrdinalIgnoreCase)).ToList() is [var parsed])
                {
                    routeSwitch.Mode = parsed;
                }
                else
                {
                    errors.Add($"{prefix}:Mode '{mode}' must be Legacy, Shadow or New.");
                }
            }

            if (route[nameof(RouteSwitch.NewPercent)] is { } percent)
            {
                if (int.TryParse(percent, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                {
                    routeSwitch.NewPercent = parsed;
                }
                else
                {
                    errors.Add($"{prefix}:NewPercent '{percent}' must be a whole number between 0 and 100.");
                }
            }

            options.Routes[route.Key] = routeSwitch;
        }

        return options;
    }

    private static void CheckKeys(IConfiguration section, string[] known, string prefix, List<string> errors)
    {
        foreach (var child in section.GetChildren())
        {
            if (!known.Contains(child.Key, StringComparer.OrdinalIgnoreCase))
            {
                errors.Add($"{prefix}:{child.Key} is not a known setting.");
            }
            else if (child.Value is null && !child.Key.Equals(nameof(StranglerOptions.Routes), StringComparison.OrdinalIgnoreCase)
                && !child.Key.Equals("SwitchFile", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"{prefix}:{child.Key} must have a value.");
            }
        }
    }
}
