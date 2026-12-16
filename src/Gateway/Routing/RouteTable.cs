using Microsoft.Extensions.Primitives;

namespace Gateway.Routing;

/// <summary>Holds the active route switches and replaces them when the configuration is reloaded.</summary>
/// <remarks>A reload that is not valid is rejected: the error is logged and the last valid switches stay active.</remarks>
public sealed class RouteTable : IDisposable
{
    private readonly IConfiguration _configuration;
    private readonly SwitchFile _switchFile;
    private readonly ILogger<RouteTable> _logger;
    private readonly IDisposable _reloadRegistration;
    private readonly Lock _reloadLock = new();
    private volatile StranglerOptions _current;
    private string? _lastRejection;

    public RouteTable(IConfiguration configuration, SwitchFile switchFile, ILogger<RouteTable> logger)
    {
        _configuration = configuration;
        _switchFile = switchFile;
        _logger = logger;

        _current = Load(out var errors)
            ?? throw new InvalidOperationException("Strangler configuration is not valid: " + string.Join(" ", errors));
        foreach (var (routeId, routeSwitch) in _current.Routes)
        {
            _logger.LogInformation("Route {RouteId} starts in mode {Mode}", routeId, Describe(routeSwitch));
        }

        _reloadRegistration = ChangeToken.OnChange(_configuration.GetReloadToken, Reload);
    }

    public StranglerOptions Current => _current;

    /// <summary>Returns the switch of a route, or null when the route has none and stays on legacy.</summary>
    public RouteSwitch? Find(string routeId)
    {
        return _current.Routes.GetValueOrDefault(routeId);
    }

    public void Dispose()
    {
        _reloadRegistration.Dispose();
    }

    private void Reload()
    {
        lock (_reloadLock)
        {
            var next = Load(out var errors);
            if (next is null)
            {
                var rejection = string.Join(" ", errors);
                if (rejection != _lastRejection)
                {
                    _lastRejection = rejection;
                    _logger.LogError("Strangler configuration reload rejected, the last valid switches stay active: {Errors}", rejection);
                }

                return;
            }

            _lastRejection = null;
            var previous = _current;
            _current = next;

            if (previous.StickyHeader != next.StickyHeader)
            {
                _logger.LogInformation("Sticky header switched from {Before} to {After}", previous.StickyHeader, next.StickyHeader);
            }

            foreach (var routeId in previous.Routes.Keys.Union(next.Routes.Keys, StringComparer.OrdinalIgnoreCase))
            {
                var before = Describe(previous.Routes.GetValueOrDefault(routeId));
                var after = Describe(next.Routes.GetValueOrDefault(routeId));
                if (before != after)
                {
                    _logger.LogInformation("Route {RouteId} switched from {Before} to {After}", routeId, before, after);
                }
            }
        }
    }

    private StranglerOptions? Load(out IReadOnlyList<string> errors)
    {
        if (_switchFile.FindProblem() is { } problem)
        {
            errors = [problem];
            return null;
        }

        var found = new List<string>();
        var options = StranglerOptionsReader.Read(_configuration.GetSection(StranglerOptions.SectionName), found);
        found.AddRange(StranglerOptionsValidator.Validate(options, ChildKeys("ReverseProxy:Routes"), ChildKeys("ReverseProxy:Clusters")));
        errors = found;
        return errors.Count == 0 ? options : null;
    }

    private HashSet<string> ChildKeys(string section)
    {
        return _configuration.GetSection(section).GetChildren().Select(child => child.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string Describe(RouteSwitch? routeSwitch)
    {
        return routeSwitch switch
        {
            null => nameof(RouteMode.Legacy),
            { Mode: RouteMode.New } => $"New {routeSwitch.NewPercent}%",
            _ => routeSwitch.Mode.ToString(),
        };
    }
}
