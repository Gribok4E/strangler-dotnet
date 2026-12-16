using System.Data;
using Legacy.App.Helpers;
using Microsoft.AspNetCore.Mvc;

namespace Legacy.App.Controllers;

[Route("health")]
public class HealthController : Controller
{
    private readonly ILogger<HealthController> _logger;

    public HealthController(ILogger<HealthController> logger)
    {
        _logger = logger;
    }

    [HttpGet("live")]
    public IActionResult Live()
    {
        return Ok(new { status = "Healthy" });
    }

    [HttpGet("ready")]
    public IActionResult Ready()
    {
        try
        {
            SqlHelper.ExecuteScalar("SELECT 1", CommandType.Text);
            return Ok(new { status = "Healthy" });
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Database is not reachable: {Reason}", ex.Message);
            return StatusCode(503, new { status = "Unhealthy" });
        }
    }
}
