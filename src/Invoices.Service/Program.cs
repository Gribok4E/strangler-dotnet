using System.Text.Json.Serialization;
using Invoices.Service.Data;
using Invoices.Service.Infrastructure;
using Invoices.Service.Invoices;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<BillingDbContext>((services, options) =>
    options.UseSqlServer(services.GetRequiredService<IConfiguration>().GetConnectionString("Billing")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<InvoiceService>();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.Converters.Add(new UtcDateTimeConverter());
});

builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseExceptionHandler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

var app = builder.Build();

if (string.IsNullOrWhiteSpace(app.Configuration.GetConnectionString("Billing")))
{
    throw new InvalidOperationException("ConnectionStrings:Billing is not set.");
}

app.UseExceptionHandler();
app.UseStatusCodePages(statusCode => Results.Problem(statusCode: statusCode.HttpContext.Response.StatusCode).ExecuteAsync(statusCode.HttpContext));
app.UseMiddleware<LegacyMediaTypeMiddleware>();
app.UseRouting();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });
app.MapInvoiceEndpoints();

app.Run();
