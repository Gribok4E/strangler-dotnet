using Microsoft.Net.Http.Headers;

namespace Invoices.Service.Infrastructure;

/// <summary>Keeps two request rules of the legacy application that minimal APIs do not have.</summary>
/// <remarks>Legacy reads a <c>text/json</c> body as JSON, and it answers 415 when a create request has no content type. Clients may depend on both.</remarks>
public sealed class LegacyMediaTypeMiddleware(RequestDelegate next)
{
    private const string TextJson = "text/json";

    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsPost(context.Request.Method))
        {
            if (MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var mediaType)
                && mediaType.MediaType.Equals(TextJson, StringComparison.OrdinalIgnoreCase))
            {
                mediaType.MediaType = "application/json";
                context.Request.ContentType = mediaType.ToString();
            }
            else if (string.IsNullOrEmpty(context.Request.ContentType) && IsCreate(context.Request.Path))
            {
                await Results.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType).ExecuteAsync(context);
                return;
            }
        }

        await next(context);
    }

    private static bool IsCreate(PathString path)
    {
        return string.Equals(path.Value?.TrimEnd('/'), "/api/invoices", StringComparison.OrdinalIgnoreCase);
    }
}
