using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace Gateway.Comparison;

/// <summary>A difference between legacy and new that the team has accepted.</summary>
/// <param name="Id">Short name written to the log and used by the parity tests.</param>
/// <param name="Reason">Why the difference is accepted.</param>
/// <param name="Applies">Decides if the rule covers a difference of a request.</param>
public sealed record AcceptedDifference(
    string Id,
    string Reason,
    Func<RequestInfo, ResponseSnapshot, ResponseSnapshot, Difference, bool> Applies);

/// <summary>The one place that says what is compared and which differences are accepted.</summary>
/// <remarks>Shadow mode and the parity tests both read this list. Add a rule here only after the owners of the API agreed to it, and keep each rule as narrow as its reason.</remarks>
public static class KnownDifferences
{
    public const string ErrorBody = "error-body";
    public const string InvalidListFilter = "invalid-list-filter";
    public const string CreateUnknownCustomer = "create-unknown-customer";
    public const string CreateDueDateOverflow = "create-due-date-overflow";

    private const string InvoicesPath = "/api/invoices";
    private const string ProblemJson = "application/problem+json";
    private static readonly string[] StatusNames = ["Open", "Paid", "Cancelled"];

    /// <summary>Response headers that must match. All other headers are ignored.</summary>
    public static IReadOnlyList<string> ComparedHeaders { get; } = ["Content-Type", "Location"];

    /// <summary>JSON fields and headers that differ between two separate writes. The parity tests skip them when each side creates its own row.</summary>
    public static IReadOnlySet<string> VolatileFields { get; } =
        new HashSet<string>(StringComparer.Ordinal) { "id", "number", "createdAt", "paidAt", "Location" };

    public static IReadOnlyList<AcceptedDifference> Accepted { get; } =
    [
        new AcceptedDifference(
            ErrorBody,
            "Legacy answers a client error as {\"error\": text} or with no body. The new service answers RFC 9457 problem details. The status code is the contract.",
            (_, legacy, @new, difference) =>
                legacy.StatusCode is >= 400 and <= 499
                && legacy.StatusCode == @new.StatusCode
                && IsProblem(@new)
                && (difference.Kind == DifferenceKind.Body || IsContentType(difference))),

        new AcceptedDifference(
            InvalidListFilter,
            "Legacy answers 200 for a customerId or status filter it cannot read: it ignores the filter, or finds nothing for customerId 0. The new service answers 400.",
            (request, legacy, @new, _) =>
                request.Method == HttpMethods.Get
                && IsInvoicesRoot(request.Path)
                && legacy.StatusCode == StatusCodes.Status200OK
                && @new.StatusCode == StatusCodes.Status400BadRequest
                && IsProblem(@new)
                && HasInvalidListFilter(request.Query)),

        new AcceptedDifference(
            CreateUnknownCustomer,
            "Legacy fails with 500 when the customer of a new invoice does not exist. The new service answers 400.",
            (request, legacy, @new, _) => IsCreateFailure(request, legacy, @new, "customerId")),

        new AcceptedDifference(
            CreateDueDateOverflow,
            "Legacy fails with 500 when the issue date plus the due days is after the year 9999. The new service answers 400.",
            (request, legacy, @new, _) => IsCreateFailure(request, legacy, @new, "issuedOn")),
    ];

    /// <summary>True when the query has a <c>customerId</c> or <c>status</c> filter that the new service rejects. Of a repeated filter only the first value counts, on both sides.</summary>
    public static bool HasInvalidListFilter(string query)
    {
        var values = QueryHelpers.ParseQuery(query);
        if (values.TryGetValue("customerId", out var customerId)
            && !IsEmptyOrPositiveNumber(customerId.FirstOrDefault()))
        {
            return true;
        }

        return values.TryGetValue("status", out var status)
            && !IsEmptyOrStatusName(status.FirstOrDefault());
    }

    /// <summary>Returns the status name that the text means, or null. Letter case and outer spaces do not count.</summary>
    public static string? StatusName(string? text)
    {
        return StatusNames.FirstOrDefault(name => string.Equals(name, text?.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsEmptyOrPositiveNumber(string? text)
    {
        return string.IsNullOrEmpty(text)
            || (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0);
    }

    private static bool IsEmptyOrStatusName(string? text)
    {
        return string.IsNullOrEmpty(text) || StatusName(text) is not null;
    }

    private static bool IsCreateFailure(RequestInfo request, ResponseSnapshot legacy, ResponseSnapshot @new, string field)
    {
        return request.Method == HttpMethods.Post
            && IsInvoicesRoot(request.Path)
            && legacy.StatusCode == StatusCodes.Status500InternalServerError
            && @new.StatusCode == StatusCodes.Status400BadRequest
            && IsProblem(@new)
            && HasFieldError(@new, field);
    }

    private static bool HasFieldError(ResponseSnapshot response, string field)
    {
        try
        {
            using var body = JsonDocument.Parse(response.Body);
            return body.RootElement.ValueKind == JsonValueKind.Object
                && body.RootElement.TryGetProperty("errors", out var errors)
                && errors.ValueKind == JsonValueKind.Object
                && errors.TryGetProperty(field, out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsProblem(ResponseSnapshot response)
    {
        var contentType = response.Headers.FirstOrDefault(h => string.Equals(h.Key, "Content-Type", StringComparison.OrdinalIgnoreCase)).Value;
        return contentType is not null && contentType.TrimStart().StartsWith(ProblemJson, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsInvoicesRoot(string path)
    {
        return string.Equals(path.TrimEnd('/'), InvoicesPath, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsContentType(Difference difference)
    {
        return difference.Kind == DifferenceKind.Header
            && string.Equals(difference.Location, "Content-Type", StringComparison.OrdinalIgnoreCase);
    }
}
