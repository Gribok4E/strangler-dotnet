namespace Legacy.App.Models;

public class CreateCustomerRequest
{
    public string Name { get; set; }

    public string Email { get; set; }

    public decimal TaxRatePercent { get; set; }
}
