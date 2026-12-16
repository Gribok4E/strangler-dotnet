using System.Data;
using Legacy.App.Helpers;
using Legacy.App.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Legacy.App.Controllers;

[Route("api/customers")]
public class CustomersController : Controller
{
    private readonly ILogger<CustomersController> _logger;

    public CustomersController(ILogger<CustomersController> logger)
    {
        _logger = logger;
    }

    [HttpGet("")]
    public IActionResult List()
    {
        try
        {
            var table = SqlHelper.ExecuteDataTable(
                "SELECT TOP (500) CustomerId, Name, Email, TaxRatePercent, CreatedAt FROM dbo.Customers ORDER BY CustomerId",
                CommandType.Text);

            var result = new List<Dictionary<string, object>>();
            foreach (DataRow row in table.Rows)
            {
                result.Add(ToCustomer(row));
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Customer list failed");
            return StatusCode(500, new { error = "Unexpected error" });
        }
    }

    [HttpGet("{id:int}")]
    public IActionResult Get(int id)
    {
        try
        {
            var table = SqlHelper.ExecuteDataTable(
                "SELECT CustomerId, Name, Email, TaxRatePercent, CreatedAt FROM dbo.Customers WHERE CustomerId = @CustomerId",
                CommandType.Text,
                new SqlParameter("@CustomerId", id));

            if (table.Rows.Count == 0)
            {
                return NotFound(new { error = "Customer not found" });
            }

            return Ok(ToCustomer(table.Rows[0]));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Customer read failed");
            return StatusCode(500, new { error = "Unexpected error" });
        }
    }

    [HttpPost("")]
    public IActionResult Create([FromBody] CreateCustomerRequest request)
    {
        try
        {
            if (request == null)
            {
                return BadRequest(new { error = "Request body is not valid" });
            }

            if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 100)
            {
                return BadRequest(new { error = "Name is required, 100 characters at most" });
            }

            if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 200 || !request.Email.Contains('@'))
            {
                return BadRequest(new { error = "Email is required, 200 characters at most" });
            }

            if (request.TaxRatePercent < 0 || request.TaxRatePercent > 100 || decimal.Round(request.TaxRatePercent, 2) != request.TaxRatePercent)
            {
                return BadRequest(new { error = "Tax rate must be between 0 and 100 with 2 decimals at most" });
            }

            var id = Convert.ToInt32(SqlHelper.ExecuteScalar(
                "INSERT INTO dbo.Customers (Name, Email, TaxRatePercent) VALUES (@Name, @Email, @TaxRatePercent); SELECT CAST(SCOPE_IDENTITY() AS INT);",
                CommandType.Text,
                new SqlParameter("@Name", request.Name.Trim()),
                new SqlParameter("@Email", request.Email.Trim()),
                new SqlParameter("@TaxRatePercent", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = request.TaxRatePercent }));

            var table = SqlHelper.ExecuteDataTable(
                "SELECT CustomerId, Name, Email, TaxRatePercent, CreatedAt FROM dbo.Customers WHERE CustomerId = @CustomerId",
                CommandType.Text,
                new SqlParameter("@CustomerId", id));

            return Created("/api/customers/" + id, ToCustomer(table.Rows[0]));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Customer create failed");
            return StatusCode(500, new { error = "Unexpected error" });
        }
    }

    private static Dictionary<string, object> ToCustomer(DataRow row)
    {
        return new Dictionary<string, object>
        {
            ["id"] = row["CustomerId"],
            ["name"] = row["Name"],
            ["email"] = row["Email"],
            ["taxRatePercent"] = row["TaxRatePercent"],
            ["createdAt"] = FormatHelper.DateTimeUtc(row["CreatedAt"]),
        };
    }
}
