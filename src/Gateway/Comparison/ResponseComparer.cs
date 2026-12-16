using System.Text;
using System.Text.Json;

namespace Gateway.Comparison;

/// <summary>Compares a legacy response with a new response by the rules of <see cref="KnownDifferences"/>.</summary>
public static class ResponseComparer
{
    public const int MaxDifferences = 20;

    private const int MaxValueLength = 200;
    private const string Missing = "<missing>";

    /// <summary>Returns every difference in status, compared headers and body.</summary>
    /// <param name="request">The request both responses answer.</param>
    /// <param name="legacy">Response of the legacy application.</param>
    /// <param name="new">Response of the new service.</param>
    /// <param name="ignoreVolatile">True when each side wrote its own row, so <see cref="KnownDifferences.VolatileFields"/> cannot match.</param>
    /// <remarks>JSON bodies are compared by value: property order and number formatting (10.5 and 10.50) do not count. At most <see cref="MaxDifferences"/> are returned.</remarks>
    public static ComparisonResult Compare(RequestInfo request, ResponseSnapshot legacy, ResponseSnapshot @new, bool ignoreVolatile = false)
    {
        var found = new List<Difference>();

        if (legacy.StatusCode != @new.StatusCode)
        {
            found.Add(new Difference(DifferenceKind.Status, "status", Invariant(legacy.StatusCode), Invariant(@new.StatusCode)));
        }

        foreach (var header in KnownDifferences.ComparedHeaders)
        {
            if (ignoreVolatile && KnownDifferences.VolatileFields.Contains(header))
            {
                continue;
            }

            var legacyValue = HeaderValue(legacy, header);
            var newValue = HeaderValue(@new, header);
            if (!string.Equals(legacyValue, newValue, StringComparison.Ordinal))
            {
                found.Add(new Difference(DifferenceKind.Header, header, legacyValue ?? Missing, newValue ?? Missing));
            }
        }

        CompareBodies(legacy.Body, @new.Body, ignoreVolatile, found);

        var differences = found
            .Take(MaxDifferences)
            .Select(difference => difference with
            {
                AcceptedBy = KnownDifferences.Accepted.FirstOrDefault(rule => rule.Applies(request, legacy, @new, difference))?.Id,
            })
            .ToList();

        return new ComparisonResult(differences);
    }

    private static string? HeaderValue(ResponseSnapshot response, string name)
    {
        var value = response.Headers.FirstOrDefault(h => string.Equals(h.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
        if (value is null)
        {
            return null;
        }

        return string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase)
            ? value.Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant()
            : value;
    }

    private static void CompareBodies(ReadOnlyMemory<byte> legacy, ReadOnlyMemory<byte> @new, bool ignoreVolatile, List<Difference> found)
    {
        if (legacy.Span.SequenceEqual(@new.Span))
        {
            return;
        }

        using var legacyJson = TryParse(legacy);
        using var newJson = TryParse(@new);
        if (legacyJson is null || newJson is null)
        {
            found.Add(new Difference(DifferenceKind.Body, "$", Text(legacy), Text(@new)));
            return;
        }

        CompareElements("$", legacyJson.RootElement, newJson.RootElement, ignoreVolatile, found);
    }

    private static void CompareElements(string path, JsonElement legacy, JsonElement @new, bool ignoreVolatile, List<Difference> found)
    {
        if (found.Count >= MaxDifferences)
        {
            return;
        }

        if (legacy.ValueKind == JsonValueKind.Object && @new.ValueKind == JsonValueKind.Object)
        {
            CompareObjects(path, legacy, @new, ignoreVolatile, found);
            return;
        }

        if (legacy.ValueKind == JsonValueKind.Array && @new.ValueKind == JsonValueKind.Array)
        {
            var legacyLength = legacy.GetArrayLength();
            var newLength = @new.GetArrayLength();
            if (legacyLength != newLength)
            {
                found.Add(new Difference(DifferenceKind.Body, path + ".length", Invariant(legacyLength), Invariant(newLength)));
            }

            for (var index = 0; index < Math.Min(legacyLength, newLength); index++)
            {
                CompareElements($"{path}[{index}]", legacy[index], @new[index], ignoreVolatile, found);
            }

            return;
        }

        if (!ScalarsEqual(legacy, @new))
        {
            found.Add(new Difference(DifferenceKind.Body, path, Shorten(legacy.GetRawText()), Shorten(@new.GetRawText())));
        }
    }

    private static void CompareObjects(string path, JsonElement legacy, JsonElement @new, bool ignoreVolatile, List<Difference> found)
    {
        foreach (var property in legacy.EnumerateObject())
        {
            if (ignoreVolatile && KnownDifferences.VolatileFields.Contains(property.Name))
            {
                continue;
            }

            var propertyPath = $"{path}.{property.Name}";
            if (@new.TryGetProperty(property.Name, out var newValue))
            {
                CompareElements(propertyPath, property.Value, newValue, ignoreVolatile, found);
            }
            else
            {
                found.Add(new Difference(DifferenceKind.Body, propertyPath, Shorten(property.Value.GetRawText()), Missing));
            }
        }

        foreach (var property in @new.EnumerateObject())
        {
            if (ignoreVolatile && KnownDifferences.VolatileFields.Contains(property.Name))
            {
                continue;
            }

            if (!legacy.TryGetProperty(property.Name, out _))
            {
                found.Add(new Difference(DifferenceKind.Body, $"{path}.{property.Name}", Missing, Shorten(property.Value.GetRawText())));
            }
        }
    }

    private static bool ScalarsEqual(JsonElement legacy, JsonElement @new)
    {
        if (legacy.ValueKind != @new.ValueKind)
        {
            return false;
        }

        return legacy.ValueKind switch
        {
            JsonValueKind.String => string.Equals(legacy.GetString(), @new.GetString(), StringComparison.Ordinal),
            JsonValueKind.Number => legacy.TryGetDecimal(out var left) && @new.TryGetDecimal(out var right)
                ? left == right
                : string.Equals(legacy.GetRawText(), @new.GetRawText(), StringComparison.Ordinal),
            JsonValueKind.Object or JsonValueKind.Array => false,
            _ => true,
        };
    }

    private static JsonDocument? TryParse(ReadOnlyMemory<byte> body)
    {
        if (body.IsEmpty)
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Text(ReadOnlyMemory<byte> body)
    {
        return body.IsEmpty ? "<empty>" : Shorten(Encoding.UTF8.GetString(body.Span[..Math.Min(body.Length, MaxValueLength * 4)]));
    }

    private static string Shorten(string value)
    {
        return value.Length <= MaxValueLength ? value : string.Concat(value.AsSpan(0, MaxValueLength), "…");
    }

    private static string Invariant(int value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
