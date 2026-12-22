using System.Security.Claims;
using Lumos.Brain;
using Lumos.Contracts;

namespace Lumos.Cloud;

/// <summary>Browser-only conversation endpoints; delegates to the shared ConversationService under a cookie auth policy.</summary>
internal static class BrowserConversationEndpoints
{
    internal static void Map(WebApplication app)
    {
        var sessions = app.MapGroup("/api/browser/conversations").RequireAuthorization("BrowserOwner");
        sessions.MapPost("", Create);
        sessions.MapGet("", List);
        sessions.MapGet("/{conversationId:guid}", GetAsync);
        sessions.MapPost("/{conversationId:guid}/messages", SendAsync);
        sessions.MapDelete("/{conversationId:guid}", DeleteAsync);
        app.MapGet("/api/browser/providers/health", HealthAsync).RequireAuthorization("BrowserOwner");
        app.MapGet("/api/browser/providers/usage", UsageAsync).RequireAuthorization("BrowserOwner");
        app.MapGet("/api/browser/tools", Tools).RequireAuthorization("BrowserOwner");
    }

    private static IResult Create(CreateConversationRequest? request, ClaimsPrincipal user,
        IConversationService service, HttpContext context)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return ConversationEndpoints.ReplyPublic(new(ConversationStatus.InvalidRequest));
        var result = service.Create(BrowserOwner(user));
        return result.Status == ConversationStatus.Succeeded
            ? Results.Created($"/api/browser/conversations/{result.Session!.ConversationId}", result)
            : ConversationEndpoints.ReplyPublic(result);
    }

    private static IResult List(ClaimsPrincipal user, IConversationService service) =>
        Results.Ok(new ConversationListResponse(service.List(BrowserOwner(user))));

    private static async Task<IResult> GetAsync(Guid conversationId, ClaimsPrincipal user,
        IConversationService service, CancellationToken cancellationToken) =>
        ConversationEndpoints.ReplyPublic(await service.GetAsync(BrowserOwner(user), conversationId, cancellationToken));

    private static async Task<IResult> SendAsync(Guid conversationId, ConversationMessageRequest request,
        ClaimsPrincipal user, IConversationService service, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        // Browser sessions may opt into tools only if the message enables them explicitly.
        var caller = new ConversationCaller(BrowserOwner(user), user.IsInRole("BrowserOwner"));
        return ConversationEndpoints.ReplyPublic(
            await service.SendAuthorizedAsync(caller, conversationId, request, cancellationToken));
    }

    private static async Task<IResult> DeleteAsync(Guid conversationId, ClaimsPrincipal user,
        IConversationService service, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        return ConversationEndpoints.ReplyPublic(
            await service.DeleteAsync(BrowserOwner(user), conversationId, cancellationToken));
    }

    private static Task<IResult> HealthAsync(BrainRuntime brain, CancellationToken cancellationToken)
        => ConversationEndpoints.MonitorPublicAsync(brain, false, cancellationToken);

    private static Task<IResult> UsageAsync(BrainRuntime brain, CancellationToken cancellationToken)
        => ConversationEndpoints.MonitorPublicAsync(brain, true, cancellationToken);

    private static IResult Tools(ClaimsPrincipal user, IToolRegistry registry, IToolAuthorizationPolicy policy, TimeProvider clock)
    {
        var context = new ToolExecutionContext(BrowserOwner(user), user.IsInRole("BrowserOwner"),
            Guid.NewGuid(), Guid.NewGuid(), clock.GetUtcNow().AddSeconds(20));
        return Results.Ok(registry.Definitions.Where(d => policy.IsAuthorized(context, d)).ToArray());
    }

    private static string BrowserOwner(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;
}
