using Gateway.Comparison;

namespace Gateway.Shadow;

/// <summary>One answered legacy request that waits for its comparison with the new service.</summary>
/// <param name="RouteId">Proxy route that matched.</param>
/// <param name="NewCluster">Proxy cluster of the new service.</param>
/// <param name="Request">Method and path of the request.</param>
/// <param name="PathAndQuery">Path and query string to repeat on the new service.</param>
/// <param name="Accept">Accept header of the client, if any.</param>
/// <param name="Legacy">The response the client received.</param>
public sealed record ShadowJob(
    string RouteId,
    string NewCluster,
    RequestInfo Request,
    string PathAndQuery,
    string? Accept,
    ResponseSnapshot Legacy);
