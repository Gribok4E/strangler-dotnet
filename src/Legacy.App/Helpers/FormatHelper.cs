using System.Globalization;

namespace Legacy.App.Helpers;

/// <summary>Shared static formatting of database values for the JSON answers.</summary>
public static class FormatHelper
{
    public static string StatusText(object code)
    {
        switch (Convert.ToString(code, CultureInfo.InvariantCulture))
        {
            case "O":
                return "Open";
            case "P":
                return "Paid";
            case "C":
                return "Cancelled";
            default:
                return "Unknown";
        }
    }

    public static string StatusCode(string text)
    {
        switch ((text ?? "").Trim().ToLowerInvariant())
        {
            case "open":
                return "O";
            case "paid":
                return "P";
            case "cancelled":
                return "C";
            default:
                return null;
        }
    }

    public static string Date(object value)
    {
        return ((DateTime)value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static string DateTimeUtc(object value)
    {
        if (value == null || value == DBNull.Value)
        {
            return null;
        }

        return ((DateTime)value).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
    }
}
