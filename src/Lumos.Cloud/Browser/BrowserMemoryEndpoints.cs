using System.Security.Claims;
using System.Text;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Lumos.Persistence.Search;

namespace Lumos.Cloud;

/// <summary>Memory management REST endpoints. All mutations require antiforgery. Never stores credentials.</summary>
internal static class BrowserMemoryEndpoints
{
    private const int MaxContentLength = 8192;
    private const int MaxCategoryLength = 50;
    private const int MaxPageSize = 100;

    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/browser/memory").RequireAuthorization("BrowserOwner");
        group.AddEndpointFilter(NoCacheFilter);
        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPut("/{id:guid}", UpdateAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
        group.MapGet("/suggestions", GetSuggestionsAsync);
        group.MapPost("/suggestions/{id:guid}/confirm", ConfirmSuggestionAsync);
        group.MapDelete("/suggestions/{id:guid}", RejectSuggestionAsync);
        group.MapGet("/search", SearchAsync);
        group.MapGet("/export", ExportAsync);
        group.MapGet("/count", CountAsync);
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal user,
        IMemoryRepository memory,
        string? category = null,
        bool? confirmed = null,
        int offset = 0,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, MaxPageSize);
        var userId = GetUserId(user);
        var filter = new MemoryFilter(category, confirmed, false, offset, limit, userId);
        var records = await memory.ListAsync(filter, cancellationToken);
        var count = await memory.CountAsync(userId, cancellationToken);
        return Results.Ok(new MemoryListDto(records.Select(MemoryRecordDto.FromEntity).ToArray(), count, offset, limit));
    }

    private static async Task<IResult> CreateAsync(
        CreateMemoryRequest? request,
        IMemoryRepository memory,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (!request.IsValid()) return Results.Problem(statusCode: 400, title: "Invalid memory data.");

        var now = DateTimeOffset.UtcNow;
        var record = new MemoryRecord
        {
            Id = Guid.NewGuid(),
            Category = request.Category,
            Content = request.Content,
            SourceType = "explicit",
            ConfidenceScore = 1.0f,
            IsOwnerConfirmed = true,
            RetentionPolicy = request.RetentionPolicy ?? "permanent",
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            UserId = GetUserId(user)
        };

        var saved = await memory.CreateAsync(record, cancellationToken);
        return Results.Created($"/api/browser/memory/{saved.Id}", MemoryRecordDto.FromEntity(saved));
    }

    private static async Task<IResult> GetAsync(
        Guid id, IMemoryRepository memory, CancellationToken cancellationToken)
    {
        var record = await memory.GetAsync(id, cancellationToken);
        if (record is null || record.IsDeleted) return Results.NotFound();
        return Results.Ok(MemoryRecordDto.FromEntity(record));
    }

    private static async Task<IResult> UpdateAsync(
        Guid id,
        UpdateMemoryRequest? request,
        IMemoryRepository memory,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (!request.IsValid()) return Results.Problem(statusCode: 400, title: "Invalid memory data.");

        var updated = await memory.UpdateAsync(id, request.Content, request.Category, cancellationToken);
        return updated ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        IMemoryRepository memory,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");

        var deleted = await memory.DeleteAsync(id, cancellationToken);
        return deleted ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> GetSuggestionsAsync(
        IMemoryRepository memory, CancellationToken cancellationToken)
    {
        var suggestions = await memory.GetPendingSuggestionsAsync(cancellationToken);
        return Results.Ok(suggestions.Select(MemoryRecordDto.FromEntity).ToArray());
    }

    private static async Task<IResult> ConfirmSuggestionAsync(
        Guid id,
        IMemoryRepository memory,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");

        var confirmed = await memory.ConfirmSuggestionAsync(id, cancellationToken);
        return confirmed ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> RejectSuggestionAsync(
        Guid id,
        IMemoryRepository memory,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");

        var rejected = await memory.RejectSuggestionAsync(id, cancellationToken);
        return rejected ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> SearchAsync(
        IMemoryRepository memory,
        MemorySearchService? searchService,
        string? q = null,
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(q)) return Results.Ok(Array.Empty<MemoryRecordDto>());
        limit = Math.Clamp(limit, 1, 50);

        IReadOnlyList<MemoryRecord> results;
        if (searchService is not null)
        {
            var searchResults = await searchService.SearchAsync(q, null, limit, cancellationToken: cancellationToken);
            results = searchResults.Select(r => r.MemoryRecord).ToArray();
        }
        else
            results = await memory.SearchKeywordAsync(q, limit, cancellationToken);

        return Results.Ok(results.Select(MemoryRecordDto.FromEntity).ToArray());
    }

    private static async Task<IResult> ExportAsync(
        ClaimsPrincipal user, IMemoryRepository memory, CancellationToken cancellationToken)
    {
        var userId = GetUserId(user);
        var all = await memory.ListAsync(new MemoryFilter(IncludeDeleted: false, Limit: 10000, UserId: userId), cancellationToken);
        var sb = new StringBuilder();
        sb.AppendLine("id,category,content,source_type,is_confirmed,created_at");
        foreach (var r in all)
        {
            var content = r.Content.Replace("\"", "\"\"");
            sb.AppendLine($"\"{r.Id}\",\"{r.Category}\",\"{content}\",\"{r.SourceType}\",{r.IsOwnerConfirmed},{r.CreatedAtUtc:O}");
        }
        return Results.Content(sb.ToString(), "text/csv", Encoding.UTF8);
    }

    private static async Task<IResult> CountAsync(
        ClaimsPrincipal user, IMemoryRepository memory, CancellationToken cancellationToken)
    {
        var count = await memory.CountAsync(GetUserId(user), cancellationToken);
        return Results.Ok(new { count });
    }

    private static Guid? GetUserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue("user-id");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}

/// <summary>Public DTO for a memory record. Never includes embeddings or audit log.</summary>
internal sealed record MemoryRecordDto(
    Guid Id,
    string Category,
    string Content,
    string SourceType,
    bool IsOwnerConfirmed,
    float ConfidenceScore,
    string RetentionPolicy,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static MemoryRecordDto FromEntity(MemoryRecord r) => new(
        r.Id, r.Category, r.Content, r.SourceType, r.IsOwnerConfirmed,
        r.ConfidenceScore, r.RetentionPolicy, r.CreatedAtUtc, r.UpdatedAtUtc);
}

/// <summary>Paginated memory list response.</summary>
internal sealed record MemoryListDto(
    IReadOnlyList<MemoryRecordDto> Items,
    int TotalCount,
    int Offset,
    int Limit);

/// <summary>Request to create an explicit (owner-confirmed) memory record.</summary>
internal sealed record CreateMemoryRequest
{
    public string Category { get; init; } = "fact";
    public string Content { get; init; } = string.Empty;
    public string? RetentionPolicy { get; init; }

    public bool IsValid() =>
        !string.IsNullOrWhiteSpace(Content) &&
        Content.Length <= 8192 &&
        Category.Length <= 50 &&
        (RetentionPolicy is null or "permanent" or "session" or "expiring");
}

/// <summary>Patch request for memory content or category.</summary>
internal sealed record UpdateMemoryRequest
{
    public string? Content { get; init; }
    public string? Category { get; init; }

    public bool IsValid() =>
        (Content is null || (Content.Length >= 1 && Content.Length <= 8192)) &&
        (Category is null || Category.Length <= 50);
}
