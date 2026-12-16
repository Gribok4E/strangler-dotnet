using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.SqlClient;

namespace Invoices.Service.Infrastructure;

/// <summary>Answers 503 with a fixed text when the database cannot be reached. The reason goes only to the log.</summary>
/// <remarks>Only connection, timeout and transient errors are handled here. Any other SQL error is a bug and stays a 500 with an error log.</remarks>
public sealed class DatabaseExceptionHandler(IProblemDetailsService problemDetails, ILogger<DatabaseExceptionHandler> logger) : IExceptionHandler
{
    private const int TimeoutNumber = -2;
    private const int DatabaseNotOpenNumber = 4060;

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var sqlException = exception as SqlException ?? exception.InnerException as SqlException;
        if (sqlException is null || !(sqlException.Class >= 20 || sqlException.IsTransient || sqlException.Number is TimeoutNumber or DatabaseNotOpenNumber))
        {
            return false;
        }

        logger.LogWarning("Database call failed with SQL error {Number}: {Reason}", sqlException.Number, sqlException.Message);

        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails =
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "Database is not available",
            },
        });
    }
}
