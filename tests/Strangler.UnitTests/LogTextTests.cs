using Gateway.Shadow;

namespace Strangler.UnitTests;

public class LogTextTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("plain text", "plain text")]
    [InlineData("a\nb", "a b")]
    [InlineData("a\r\nwarn: forged\tline\u0000\u001b[31m", "a  warn: forged line  [31m")]
    [InlineData("a\u0085b", "a b")]
    public void Control_characters_become_spaces(string? value, string? expected)
    {
        Assert.Equal(expected, LogText.Clean(value));
    }
}
