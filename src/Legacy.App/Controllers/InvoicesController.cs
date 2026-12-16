using System.Data;
using System.Globalization;
using Legacy.App.Helpers;
using Legacy.App.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace Legacy.App.Controllers;

[Route("api/invoices")]
public class InvoicesController : Controller
{
    private readonly ILogger<InvoicesController> _logger;

    public InvoicesController(ILogger<InvoicesController> logger)
    {
        _logger = logger;
    }

    [HttpGet("")]
    public IActionResult List(string customerId, string status)
    {
        try
        {
            object customerFilter = DBNull.Value;
            if (int.TryParse(customerId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedCustomerId))
            {
                customerFilter = parsedCustomerId;
            }

            object statusFilter = DBNull.Value;
            var statusCode = FormatHelper.StatusCode(status);
            if (statusCode != null)
            {
                statusFilter = statusCode;
            }

            var table = SqlHelper.ExecuteDataTable(
                "dbo.usp_Invoice_List",
                CommandType.StoredProcedure,
                new SqlParameter("@CustomerId", customerFilter),
                new SqlParameter("@Status", statusFilter));

            var result = new List<Dictionary<string, object>>();
            foreach (DataRow row in table.Rows)
            {
                result.Add(new Dictionary<string, object>
                {
                    ["id"] = row["InvoiceId"],
                    ["number"] = row["Number"],
                    ["customerId"] = row["CustomerId"],
                    ["customerName"] = row["CustomerName"],
                    ["status"] = FormatHelper.StatusText(row["Status"]),
                    ["issuedOn"] = FormatHelper.Date(row["IssuedOn"]),
                    ["dueOn"] = FormatHelper.Date(row["DueOn"]),
                    ["total"] = row["Total"],
                });
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invoice list failed");
            return StatusCode(500, new { error = "Unexpected error" });
        }
    }

    [HttpGet("{id:int}")]
    public IActionResult Get(int id)
    {
        try
        {
            var invoice = LoadInvoice(id);
            if (invoice == null)
            {
                return NotFound(new { error = "Invoice not found" });
            }

            return Ok(invoice);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invoice read failed");
            return StatusCode(500, new { error = "Unexpected error" });
        }
    }

    [HttpPost("")]
    public IActionResult Create([FromBody] CreateInvoiceRequest request)
    {
        try
        {
            if (request == null)
            {
                return BadRequest(new { error = "Request body is not valid" });
            }

            if (request.CustomerId <= 0)
            {
                return BadRequest(new { error = "Customer id is required" });
            }

            var issuedOn = DateTime.UtcNow.Date;
            if (request.IssuedOn != null
                && !DateTime.TryParseExact(request.IssuedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out issuedOn))
            {
                return BadRequest(new { error = "Issue date must have the format yyyy-MM-dd" });
            }

            var dueDays = request.DueDays ?? 30;
            if (dueDays < 0 || dueDays > 365)
            {
                return BadRequest(new { error = "Due days must be between 0 and 365" });
            }

            if (request.Lines == null || request.Lines.Count == 0 || request.Lines.Count > 100)
            {
                return BadRequest(new { error = "An invoice needs 1 to 100 lines" });
            }

            foreach (var line in request.Lines)
            {
                if (line == null)
                {
                    return BadRequest(new { error = "A line must not be empty" });
                }

                if (string.IsNullOrWhiteSpace(line.Description) || line.Description.Trim().Length > 200)
                {
                    return BadRequest(new { error = "Line description is required, 200 characters at most" });
                }

                if (line.Quantity < 1 || line.Quantity > 10000)
                {
                    return BadRequest(new { error = "Line quantity must be between 1 and 10000" });
                }

                if (line.UnitPrice < 0 || line.UnitPrice > 1000000 || decimal.Round(line.UnitPrice, 2) != line.UnitPrice)
                {
                    return BadRequest(new { error = "Line unit price must be between 0 and 1000000 with 2 decimals at most" });
                }
            }

            int invoiceId;
            using (var connection = new SqlConnection(SqlHelper.ConnectionString))
            {
                connection.Open();
                using (var transaction = connection.BeginTransaction())
                {
                    var idParameter = new SqlParameter("@InvoiceId", SqlDbType.Int) { Direction = ParameterDirection.Output };
                    SqlHelper.ExecuteNonQuery(
                        connection,
                        transaction,
                        "dbo.usp_Invoice_Insert",
                        CommandType.StoredProcedure,
                        new SqlParameter("@CustomerId", request.CustomerId),
                        new SqlParameter("@IssuedOn", SqlDbType.Date) { Value = issuedOn },
                        new SqlParameter("@DueDays", dueDays),
                        idParameter);
                    invoiceId = (int)idParameter.Value;

                    var lineNo = 1;
                    foreach (var line in request.Lines)
                    {
                        SqlHelper.ExecuteNonQuery(
                            connection,
                            transaction,
                            "INSERT INTO dbo.InvoiceLines (InvoiceId, [LineNo], Description, Quantity, UnitPrice, LineTotal) "
                            + "VALUES (@InvoiceId, @LineNo, @Description, @Quantity, @UnitPrice, @Quantity * @UnitPrice)",
                            CommandType.Text,
                            new SqlParameter("@InvoiceId", invoiceId),
                            new SqlParameter("@LineNo", lineNo),
                            new SqlParameter("@Description", SqlDbType.NVarChar, 200) { Value = line.Description.Trim() },
                            new SqlParameter("@Quantity", line.Quantity),
                            new SqlParameter("@UnitPrice", SqlDbType.Decimal) { Precision = 18, Scale = 2, Value = line.UnitPrice });
                        lineNo++;
                    }

                    SqlHelper.ExecuteNonQuery(
                        connection,
                        transaction,
                        "dbo.usp_Invoice_RecalculateTotals",
                        CommandType.StoredProcedure,
                        new SqlParameter("@InvoiceId", invoiceId));

                    transaction.Commit();
                }
            }

            return Created("/api/invoices/" + invoiceId, LoadInvoice(invoiceId));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invoice create failed");
            return StatusCode(500, new { error = "Unexpected error" });
        }
    }

    [HttpPost("{id:int}/pay")]
    public IActionResult Pay(int id)
    {
        return ChangeStatus(id, "dbo.usp_Invoice_Pay", "Only an open invoice can be paid");
    }

    [HttpPost("{id:int}/cancel")]
    public IActionResult Cancel(int id)
    {
        return ChangeStatus(id, "dbo.usp_Invoice_Cancel", "Only an open invoice can be cancelled");
    }

    private IActionResult ChangeStatus(int id, string procedure, string conflictMessage)
    {
        try
        {
            var affected = Convert.ToInt32(SqlHelper.ExecuteScalar(
                procedure,
                CommandType.StoredProcedure,
                new SqlParameter("@InvoiceId", id)));

            var invoice = LoadInvoice(id);
            if (invoice == null)
            {
                return NotFound(new { error = "Invoice not found" });
            }

            if (affected == 0)
            {
                return Conflict(new { error = conflictMessage });
            }

            return Ok(invoice);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invoice status change failed");
            return StatusCode(500, new { error = "Unexpected error" });
        }
    }

    private static Dictionary<string, object> LoadInvoice(int id)
    {
        var dataSet = SqlHelper.ExecuteDataSet(
            "dbo.usp_Invoice_GetById",
            CommandType.StoredProcedure,
            new SqlParameter("@InvoiceId", id));

        if (dataSet.Tables[0].Rows.Count == 0)
        {
            return null;
        }

        var row = dataSet.Tables[0].Rows[0];
        var lines = new List<Dictionary<string, object>>();
        foreach (DataRow line in dataSet.Tables[1].Rows)
        {
            lines.Add(new Dictionary<string, object>
            {
                ["lineNo"] = line["LineNo"],
                ["description"] = line["Description"],
                ["quantity"] = line["Quantity"],
                ["unitPrice"] = line["UnitPrice"],
                ["lineTotal"] = line["LineTotal"],
            });
        }

        return new Dictionary<string, object>
        {
            ["id"] = row["InvoiceId"],
            ["number"] = row["Number"],
            ["customerId"] = row["CustomerId"],
            ["customerName"] = row["CustomerName"],
            ["status"] = FormatHelper.StatusText(row["Status"]),
            ["issuedOn"] = FormatHelper.Date(row["IssuedOn"]),
            ["dueOn"] = FormatHelper.Date(row["DueOn"]),
            ["taxRate"] = row["TaxRate"],
            ["subtotal"] = row["Subtotal"],
            ["tax"] = row["Tax"],
            ["total"] = row["Total"],
            ["createdAt"] = FormatHelper.DateTimeUtc(row["CreatedAt"]),
            ["paidAt"] = FormatHelper.DateTimeUtc(row["PaidAt"]),
            ["lines"] = lines,
        };
    }
}
