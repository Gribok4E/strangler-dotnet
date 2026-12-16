namespace Gateway.Shadow;

public static class LogText
{
    /// <summary>Replaces control characters with spaces, so text from a request or a response cannot start a new log line.</summary>
    public static string? Clean(string? value)
    {
        return value is null || !value.Any(char.IsControl)
            ? value
            : string.Create(value.Length, value, (span, source) =>
            {
                for (var index = 0; index < source.Length; index++)
                {
                    span[index] = char.IsControl(source[index]) ? ' ' : source[index];
                }
            });
    }
}
