namespace Gateway.Comparison;

/// <summary>The request a pair of responses belongs to.</summary>
/// <param name="Method">HTTP method.</param>
/// <param name="Path">Path without the query string.</param>
/// <param name="Query">Query string with or without the leading question mark, or empty.</param>
public sealed record RequestInfo(string Method, string Path, string Query = "");

/// <summary>One response, reduced to the parts that are compared.</summary>
/// <param name="StatusCode">HTTP status code.</param>
/// <param name="Headers">Only the headers named in <see cref="KnownDifferences.ComparedHeaders"/>.</param>
/// <param name="Body">The full response body.</param>
public sealed record ResponseSnapshot(int StatusCode, IReadOnlyDictionary<string, string> Headers, ReadOnlyMemory<byte> Body);

public enum DifferenceKind
{
    Status,
    Header,
    Body,
}

/// <summary>One difference between the legacy and the new response.</summary>
/// <param name="Kind">The part of the response that differs.</param>
/// <param name="Location">Header name, or a JSON path such as <c>$.lines[0].lineTotal</c>.</param>
/// <param name="Legacy">Value in the legacy response.</param>
/// <param name="New">Value in the new response.</param>
/// <param name="AcceptedBy">Id of the rule in <see cref="KnownDifferences.Accepted"/> that accepts it, or null.</param>
public sealed record Difference(DifferenceKind Kind, string Location, string? Legacy, string? New, string? AcceptedBy = null);

public sealed record ComparisonResult(IReadOnlyList<Difference> Differences)
{
    public IEnumerable<Difference> Unexpected => Differences.Where(d => d.AcceptedBy is null);

    public IEnumerable<Difference> Accepted => Differences.Where(d => d.AcceptedBy is not null);

    /// <summary>True when no difference is left outside the accepted list.</summary>
    public bool IsMatch => !Unexpected.Any();
}
