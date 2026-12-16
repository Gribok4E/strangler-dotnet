namespace Invoices.Service.Data;

public sealed class InvoiceLine
{
    public int InvoiceId { get; set; }

    public int LineNo { get; set; }

    public required string Description { get; set; }

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }
}
