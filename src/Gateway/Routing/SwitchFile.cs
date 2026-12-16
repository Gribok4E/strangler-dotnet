using System.Text.Json;

namespace Gateway.Routing;

/// <summary>The optional JSON file that holds the route switches and is reloaded when it changes.</summary>
public sealed class SwitchFile
{
    public const string PathKey = "Strangler:SwitchFile";

    private static readonly JsonDocumentOptions JsonOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly string? _path;
    private bool _wasRead;

    private SwitchFile(string? path)
    {
        _path = path;
    }

    /// <summary>Adds the file named by <c>Strangler:SwitchFile</c> to the configuration, if that setting has a value.</summary>
    public static SwitchFile AddTo(ConfigurationManager configuration, IHostEnvironment environment)
    {
        var path = configuration[PathKey];
        if (string.IsNullOrWhiteSpace(path))
        {
            return new SwitchFile(null);
        }

        var fullPath = Path.GetFullPath(path, environment.ContentRootPath);
        configuration.AddJsonFile(source =>
        {
            source.Path = fullPath;
            source.Optional = true;
            source.ReloadOnChange = true;
            source.OnLoadException = context => context.Ignore = true;
            source.ResolveFileProvider();
        });

        return new SwitchFile(fullPath);
    }

    /// <summary>Returns why the file cannot be used right now, or null when it can.</summary>
    /// <remarks>A file that never existed is fine: the switches then come from the other configuration sources. A file that was read before and is now gone or broken is a problem, and stays one until it is fixed.</remarks>
    /// <summary>Finds content that the configuration reader would drop without an error: a value that is not an object where one is needed, a null, a list, or a key that is written twice.</summary>
    public static string? FindShapeProblem(JsonElement element, string name, bool isScalarAllowed)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in element.EnumerateObject())
                {
                    if (!seen.Add(property.Name))
                    {
                        return $"'{property.Name}' is written twice in {name}.";
                    }

                    if (FindShapeProblem(property.Value, $"'{property.Name}'", isScalarAllowed: true) is { } problem)
                    {
                        return problem;
                    }
                }

                return null;
            case JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False when isScalarAllowed:
                return null;
            default:
                return $"{name} must be {(isScalarAllowed ? "a text, a number or an object" : "a JSON object")}.";
        }
    }

    public string? FindProblem()
    {
        if (_path is null)
        {
            return null;
        }

        try
        {
            if (!File.Exists(_path))
            {
                return _wasRead ? "The switch file is missing." : null;
            }

            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var document = JsonDocument.Parse(stream, JsonOptions);
            if (FindShapeProblem(document.RootElement, "the file", isScalarAllowed: false) is { } shapeProblem)
            {
                return "The switch file could not be read: " + shapeProblem;
            }

            _wasRead = true;
            return null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return "The switch file could not be read: " + exception.Message;
        }
    }
}
