namespace Invoices.Service.Invoices;

/// <summary>Checks a create request against <see cref="InvoiceLimits"/>.</summary>
public static class CreateInvoiceValidator
{
    /// <summary>Returns the errors by field name. An empty result means the request is valid.</summary>
    public static Dictionary<string, string[]> Validate(CreateInvoiceRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.CustomerId <= 0)
        {
            errors["customerId"] = ["Customer id is required."];
        }

        if (request.DueDays is < 0 or > InvoiceLimits.MaxDueDays)
        {
            errors["dueDays"] = [$"Due days must be between 0 and {InvoiceLimits.MaxDueDays}."];
        }

        if (request.Lines is null || request.Lines.Count == 0 || request.Lines.Count > InvoiceLimits.MaxLines)
        {
            errors["lines"] = [$"An invoice needs 1 to {InvoiceLimits.MaxLines} lines."];
            return errors;
        }

        for (var index = 0; index < request.Lines.Count; index++)
        {
            var line = request.Lines[index];
            if (line is null)
            {
                errors[$"lines[{index}]"] = ["A line must not be empty."];
                continue;
            }

            if (string.IsNullOrWhiteSpace(line.Description) || line.Description.Trim().Length > InvoiceLimits.MaxDescriptionLength)
            {
                errors[$"lines[{index}].description"] = [$"Description is required, {InvoiceLimits.MaxDescriptionLength} characters at most."];
            }

            if (line.Quantity is < 1 or > InvoiceLimits.MaxQuantity)
            {
                errors[$"lines[{index}].quantity"] = [$"Quantity must be between 1 and {InvoiceLimits.MaxQuantity}."];
            }

            if (line.UnitPrice < 0 || line.UnitPrice > InvoiceLimits.MaxUnitPrice || decimal.Round(line.UnitPrice, 2) != line.UnitPrice)
            {
                errors[$"lines[{index}].unitPrice"] = [$"Unit price must be between 0 and {InvoiceLimits.MaxUnitPrice:0} with 2 decimals at most."];
            }
        }

        return errors;
    }
}
