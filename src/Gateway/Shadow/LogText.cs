namespace Gateway.Shadow;

public static class LogText
{
    /// <summary>Replaces control characters with spaces, so text from a request or a response cannot start a new log line.</summary>
    /// <remarks>Line breaks go through <see cref="string.Replace(char, char)"/> on every path, because code scanning knows that call as a log sanitizer.</remarks>
    public static string? Clean(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var text = value.Replace('\r', ' ').Replace('\n', ' ');
        return text.Any(char.IsControl)
            ? string.Create(text.Length, text, (span, source) =>
            {
                for (var index = 0; index < source.Length; index++)
                {
                    span[index] = char.IsControl(source[index]) ? ' ' : source[index];
                }
            })
            : text;
    }
}
