using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartFlow.Api.Contracts;
using SmartFlow.Api.Data;
using SmartFlow.Api.Models;
using SmartFlow.Api.Review;

namespace SmartFlow.Api.Endpoints;

public static class SupportRequestEndpoints
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    // The largest valid payload is about 35 KB (all fields at maximum length, non-ASCII text escaped as \uXXXX).
    // Larger bodies are rejected with 413 before they are read and deserialized (SF-03).
    public const long MaxRequestBodyBytes = 64 * 1024;

    // Name of the rate limiter policy configured in Program.cs (SF-04).
    public const string RateLimitPolicy = "support-requests";

    public static IEndpointRouteBuilder MapSupportRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/requests").RequireRateLimiting(RateLimitPolicy);

        // Writing (n8n) and reading (stored personal data) need different API keys.
        group.MapPost("/", Create)
            .AddEndpointFilter(new ApiKeyEndpointFilter(ApiKeyEndpointFilter.WriteKeyConfiguration))
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBodyBytes));
        group.MapGet("/", List)
            .AddEndpointFilter(new ApiKeyEndpointFilter(ApiKeyEndpointFilter.ReadKeyConfiguration));
        group.MapGet("/{id:guid}", GetById)
            .AddEndpointFilter(new ApiKeyEndpointFilter(ApiKeyEndpointFilter.ReadKeyConfiguration));

        return app;
    }

    private static async Task<IResult> Create(
        CreateSupportRequestDto dto,
        SmartFlowDbContext db,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        var errors = Validate(dto);
        if (errors is not null)
        {
            return TypedResults.ValidationProblem(errors);
        }

        // After successful validation the required values are guaranteed to be present.
        var request = new SupportRequest
        {
            Id = Guid.NewGuid(),
            OriginalText = dto.OriginalText!,
            SenderEmail = dto.SenderEmail,
            Category = dto.Category!.Value,
            Priority = dto.Priority!.Value,
            Summary = dto.Summary!,
            SuggestedAction = dto.SuggestedAction!,
            ModelName = dto.ModelName!,
            CreatedAtUtc = time.GetUtcNow().UtcDateTime,
            // Flags only; the classification is stored as the model returned it (SF-08).
            NeedsReview = PromptInjectionDetector.LooksLikeInstruction(dto.OriginalText!)
                || PromptInjectionDetector.HasSuspiciousOutput(dto.Summary!, dto.SuggestedAction!)
        };

        db.SupportRequests.Add(request);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created($"/api/requests/{request.Id}", ToResponse(request));
    }

    private static async Task<IResult> GetById(Guid id, SmartFlowDbContext db, CancellationToken cancellationToken)
    {
        var request = await db.SupportRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

        return request is null ? TypedResults.NotFound() : TypedResults.Ok(ToResponse(request));
    }

    private static async Task<IResult> List(
        SmartFlowDbContext db,
        RequestCategory? category,
        RequestPriority? priority,
        bool? needsReview,
        CancellationToken cancellationToken,
        int page = 1,
        int pageSize = DefaultPageSize)
    {
        if (page < 1 || pageSize < 1 || pageSize > MaxPageSize)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["paging"] = [$"page must be >= 1 and pageSize must be between 1 and {MaxPageSize}."]
            });
        }

        var query = db.SupportRequests.AsNoTracking();
        if (category is not null)
        {
            query = query.Where(r => r.Category == category);
        }
        if (priority is not null)
        {
            query = query.Where(r => r.Priority == priority);
        }
        if (needsReview is not null)
        {
            query = query.Where(r => r.NeedsReview == needsReview);
        }

        // Filtering, counting, sorting and paging all run as SQL in the database.
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(new PagedResponse<SupportRequestResponse>(
            items.Select(ToResponse).ToList(), page, pageSize, totalCount));
    }

    private static SupportRequestResponse ToResponse(SupportRequest r) => new(
        r.Id, r.OriginalText, r.SenderEmail, r.Category, r.Priority,
        r.Summary, r.SuggestedAction, r.ModelName, r.CreatedAtUtc, r.NeedsReview);

    // Runs the DataAnnotations rules of the DTO and returns errors keyed by camelCase JSON field name,
    // or null when the object is valid.
    private static Dictionary<string, string[]>? Validate(object model)
    {
        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true))
        {
            return null;
        }

        return results
            .SelectMany(r => r.MemberNames.Select(member => (Field: JsonNamingPolicy.CamelCase.ConvertName(member), Message: r.ErrorMessage ?? "Invalid value.")))
            .GroupBy(e => e.Field)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());
    }
}
