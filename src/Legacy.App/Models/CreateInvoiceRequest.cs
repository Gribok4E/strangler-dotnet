namespace Legacy.App.Models;

public class CreateInvoiceRequest
{
    public int CustomerId { get; set; }

    public string IssuedOn { get; set; }

    public int? DueDays { get; set; }

    public List<CreateInvoiceLine> Lines { get; set; }
}

public class CreateInvoiceLine
{
    public string Description { get; set; }

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }
}
