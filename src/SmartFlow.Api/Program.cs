using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SmartFlow.Api.Data;
using SmartFlow.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

// Read and write enums as strings ("Billing") instead of numbers (0).
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Injected clock: production uses the system time, tests use a fake time.
builder.Services.AddSingleton(TimeProvider.System);

// SQLite database. The connection string comes from configuration
// (appsettings.json locally, the ConnectionStrings__SmartFlow environment variable in Docker).
builder.Services.AddDbContext<SmartFlowDbContext>((services, options) =>
    options.UseSqlite(services.GetRequiredService<IConfiguration>().GetConnectionString("SmartFlow")));

builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks();

// Rate limit for /api/requests (SF-04): a fixed window per key role. Rate limiting runs before the API key
// check, so requests without a valid key get their own bucket and cannot use up the limit of n8n (write key)
// or of readers (read key). All clients reach the API from the same machine, so partitioning by IP address
// would not help. Excess requests get 429 immediately.
var rateLimit = builder.Configuration.GetValue("SmartFlow:RateLimit:PermitLimit", 60);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(SupportRequestEndpoints.RateLimitPolicy, httpContext =>
    {
        var configuration = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var role =
            ApiKeyEndpointFilter.HasValidKey(httpContext, configuration, ApiKeyEndpointFilter.WriteKeyConfiguration) ? "write"
            : ApiKeyEndpointFilter.HasValidKey(httpContext, configuration, ApiKeyEndpointFilter.ReadKeyConfiguration) ? "read"
            : "no-valid-key";

        return RateLimitPartition.GetFixedWindowLimiter(role, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = rateLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

var app = builder.Build();

// Create or upgrade the database schema at startup.
// Fine for a single-instance MVP; larger systems run migrations as a separate deployment step.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<SmartFlowDbContext>().Database.Migrate();
}

app.UseRateLimiter();

app.MapHealthChecks("/health");
app.MapSupportRequestEndpoints();

app.Run();
