namespace Invoices.Service.Data;

/// <summary>Invoice state. The database stores one letter per state, see <see cref="InvoiceStatusCodes"/>.</summary>
public enum InvoiceStatus
{
    Open,
    Paid,
    Cancelled,
}

/// <summary>Maps <see cref="InvoiceStatus"/> to the one-letter codes of the legacy schema.</summary>
public static class InvoiceStatusCodes
{
    public static string ToCode(InvoiceStatus status)
    {
        return status switch
        {
            InvoiceStatus.Open => "O",
            InvoiceStatus.Paid => "P",
            InvoiceStatus.Cancelled => "C",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown invoice status."),
        };
    }

    /// <summary>Returns the status with this exact name, or null. Letter case and outer spaces do not count.</summary>
    public static InvoiceStatus? FromName(string name)
    {
        foreach (var status in Enum.GetValues<InvoiceStatus>())
        {
            if (string.Equals(status.ToString(), name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return status;
            }
        }

        return null;
    }

    public static InvoiceStatus FromCode(string code)
    {
        return code switch
        {
            "O" => InvoiceStatus.Open,
            "P" => InvoiceStatus.Paid,
            "C" => InvoiceStatus.Cancelled,
            _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown invoice status code."),
        };
    }
}
