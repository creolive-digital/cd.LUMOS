using System.Security.Claims;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;

namespace Lumos.Cloud;

/// <summary>Persistent conversation history endpoints — separate from in-memory BrowserConversationEndpoints.</summary>
internal static class BrowserPersistentConversationEndpoints
{
    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/browser/history").RequireAuthorization("BrowserOwner");
        group.AddEndpointFilter(NoCacheFilter);
        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPut("/{id:guid}/title", RenameAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
        group.MapGet("/{id:guid}/messages", GetMessagesAsync);
        group.MapGet("/count", CountAsync);
    }

    private static async Task<IResult> ListAsync(
        IConversationRepository conversations,
        int offset = 0,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 100);
        var list = await conversations.ListAsync(offset, limit, cancellationToken);
        var total = await conversations.CountAsync(cancellationToken);
        return Results.Ok(new PersistentConversationListDto(
            list.Select(PersistentConversationDto.FromEntity).ToArray(), total, offset, limit));
    }

    private static async Task<IResult> CreateAsync(
        CreatePersistentConversationRequest? request,
        IConversationRepository conversations,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        var title = request?.Title?.Trim();
        if (string.IsNullOrWhiteSpace(title)) title = "New conversation";
        if (title.Length > 200) return Results.Problem(statusCode: 400, title: "Title too long.");
        var created = await conversations.CreateAsync(title, cancellationToken);
        return Results.Created($"/api/browser/history/{created.Id}", PersistentConversationDto.FromEntity(created));
    }

    private static async Task<IResult> GetAsync(
        Guid id, IConversationRepository conversations, CancellationToken cancellationToken)
    {
        var conv = await conversations.GetAsync(id, cancellationToken);
        return conv is null ? Results.NotFound() : Results.Ok(PersistentConversationDto.FromEntity(conv));
    }

    private static async Task<IResult> RenameAsync(
        Guid id,
        RenamePersistentConversationRequest? request,
        IConversationRepository conversations,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null || string.IsNullOrWhiteSpace(request.Title))
            return Results.Problem(statusCode: 400, title: "Title required.");
        if (request.Title.Length > 200)
            return Results.Problem(statusCode: 400, title: "Title too long.");
        var renamed = await conversations.RenameAsync(id, request.Title.Trim(), cancellationToken);
        return renamed ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        IConversationRepository conversations,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        var deleted = await conversations.DeleteAsync(id, cancellationToken);
        return deleted ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> GetMessagesAsync(
        Guid id,
        IConversationRepository conversations,
        int offset = 0,
        int limit = 100,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 200);
        var conv = await conversations.GetAsync(id, cancellationToken);
        if (conv is null) return Results.NotFound();
        var messages = await conversations.GetMessagesAsync(id, offset, limit, cancellationToken);
        return Results.Ok(messages.Select(PersistentMessageDto.FromEntity).ToArray());
    }

    private static async Task<IResult> CountAsync(
        IConversationRepository conversations, CancellationToken cancellationToken)
    {
        var count = await conversations.CountAsync(cancellationToken);
        return Results.Ok(new { count });
    }

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}

/// <summary>Persistent conversation summary DTO (no messages inline).</summary>
internal sealed record PersistentConversationDto(
    Guid Id,
    string Title,
    int MessageCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc)
{
    public static PersistentConversationDto FromEntity(Conversation c) => new(
        c.Id, c.Title, c.MessageCount, c.CreatedAtUtc, c.UpdatedAtUtc);
}

/// <summary>Paginated persistent conversation list response.</summary>
internal sealed record PersistentConversationListDto(
    IReadOnlyList<PersistentConversationDto> Items,
    int TotalCount,
    int Offset,
    int Limit);

/// <summary>Persistent conversation message DTO.</summary>
internal sealed record PersistentMessageDto(
    Guid Id,
    string Role,
    string Content,
    DateTimeOffset CreatedAtUtc,
    bool IsVisible)
{
    public static PersistentMessageDto FromEntity(Lumos.Persistence.Entities.ConversationMessage m) => new(
        m.Id, m.Role, m.Content, m.CreatedAtUtc, m.IsVisible);
}

/// <summary>Request to create a persistent conversation.</summary>
internal sealed record CreatePersistentConversationRequest(string? Title);

/// <summary>Request to rename a persistent conversation.</summary>
internal sealed record RenamePersistentConversationRequest(string? Title);
