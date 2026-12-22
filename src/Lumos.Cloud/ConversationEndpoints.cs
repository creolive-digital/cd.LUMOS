using System.Security.Claims;
using System.Text.Json.Serialization;
using Lumos.Brain;
using Lumos.Contracts;

namespace Lumos.Cloud;

/// <summary>Strict empty creation body; no owner, role or personality input is accepted.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CreateConversationRequest;

/// <summary>Owner-visible bounded metadata collection.</summary>
internal sealed record ConversationListResponse(IReadOnlyList<ConversationSummary> Conversations);
/// <summary>Safe per-provider health without credentials, model responses or usage duplication.</summary>
internal sealed record ProviderHealthView(string ProviderId, ProviderHealth Health, CircuitState Circuit,
    DateTimeOffset? CooldownUntilUtc, int ConsecutiveTransientFailures);
/// <summary>Safe provider identity and numeric/nullable usage only.</summary>
internal sealed record ProviderUsageView(string ProviderId, ProviderUsage Usage);
/// <summary>Optional provider setup status and observed health.</summary>
internal sealed record ProviderHealthResponse(BrainConfigurationStatus ConfigurationStatus, IReadOnlyList<ProviderHealthView> Providers);
/// <summary>Optional provider setup status and process-lifetime accounting.</summary>
internal sealed record ProviderUsageResponse(BrainConfigurationStatus ConfigurationStatus, IReadOnlyList<ProviderUsageView> Providers);

/// <summary>Owner-only sessions, optional allowlisted tools, discovery and sanitized provider monitoring.</summary>
internal static class ConversationEndpoints
{
    internal static void Map(WebApplication app)
    {
        var sessions = app.MapGroup("/api/conversations").RequireAuthorization("Owner");
        sessions.MapPost("", Create);
        sessions.MapGet("", List);
        sessions.MapGet("/{conversationId:guid}", GetAsync);
        sessions.MapPost("/{conversationId:guid}/messages", SendAsync);
        sessions.MapDelete("/{conversationId:guid}", DeleteAsync);
        app.MapGet("/api/providers/health", HealthAsync).RequireAuthorization("Owner");
        app.MapGet("/api/providers/usage", UsageAsync).RequireAuthorization("Owner");
        app.MapGet("/api/tools", Tools).RequireAuthorization("Owner");
    }

    private static IResult Tools(ClaimsPrincipal user, IToolRegistry registry, IToolAuthorizationPolicy policy, TimeProvider clock, bool includeCodex = false)
    {
        var context = new ToolExecutionContext(Owner(user), user.IsInRole("Owner"), Guid.NewGuid(), Guid.NewGuid(), clock.GetUtcNow().AddSeconds(20))
        { AllowCodexTools = includeCodex };
        return Results.Ok(registry.Definitions.Where(d => policy.IsAuthorized(context, d)).ToArray());
    }

    private static IResult Create(CreateConversationRequest request, ClaimsPrincipal user, IConversationService service)
    {
        if (request is null) return Reply(new(ConversationStatus.InvalidRequest));
        var result = service.Create(Owner(user));
        return result.Status == ConversationStatus.Succeeded
            ? Results.Created($"/api/conversations/{result.Session!.ConversationId}", result) : Reply(result);
    }

    private static IResult List(ClaimsPrincipal user, IConversationService service) =>
        Results.Ok(new ConversationListResponse(service.List(Owner(user))));

    private static async Task<IResult> GetAsync(Guid conversationId, ClaimsPrincipal user, IConversationService service, CancellationToken cancellationToken) =>
        Reply(await service.GetAsync(Owner(user), conversationId, cancellationToken));

    private static async Task<IResult> SendAsync(Guid conversationId, ConversationMessageRequest request,
        ClaimsPrincipal user, IConversationService service, CancellationToken cancellationToken) =>
        Reply(await service.SendAuthorizedAsync(new(Owner(user), user.IsInRole("Owner")), conversationId, request, cancellationToken));

    private static async Task<IResult> DeleteAsync(Guid conversationId, ClaimsPrincipal user, IConversationService service, CancellationToken cancellationToken) =>
        Reply(await service.DeleteAsync(Owner(user), conversationId, cancellationToken));

    private static Task<IResult> HealthAsync(BrainRuntime brain, CancellationToken cancellationToken) => MonitorPublicAsync(brain, false, cancellationToken);
    private static Task<IResult> UsageAsync(BrainRuntime brain, CancellationToken cancellationToken) => MonitorPublicAsync(brain, true, cancellationToken);

    internal static async Task<IResult> MonitorPublicAsync(BrainRuntime brain, bool usage, CancellationToken caller)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(caller);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var snapshots = brain.Providers is { } manager ? await manager.GetSnapshotsAsync(deadline.Token) : [];
            return usage
                ? Results.Ok(new ProviderUsageResponse(brain.ConfigurationStatus, snapshots.Select(s => new ProviderUsageView(s.ProviderId, s.Usage)).ToArray()))
                : Results.Ok(new ProviderHealthResponse(brain.ConfigurationStatus, snapshots.Select(s =>
                    new ProviderHealthView(s.ProviderId, s.Health, s.Circuit, s.CooldownUntilUtc, s.ConsecutiveTransientFailures)).ToArray()));
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        { return Results.Json(new ConversationOutcome(caller.IsCancellationRequested ? ConversationStatus.Cancelled : ConversationStatus.Busy), statusCode: caller.IsCancellationRequested ? 499 : 503); }
    }

    private static string Owner(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    internal static IResult ReplyPublic(ConversationOutcome outcome) => Reply(outcome);

    private static IResult Reply(ConversationOutcome outcome) => Results.Json(outcome, statusCode: outcome.Status switch
    {
        ConversationStatus.Succeeded => 200,
        ConversationStatus.InvalidRequest => 400,
        ConversationStatus.Forbidden => 403,
        ConversationStatus.NotFound => 404,
        ConversationStatus.Busy => 429,
        ConversationStatus.CapacityExceeded or ConversationStatus.ProviderUnavailable => 503,
        ConversationStatus.Cancelled => 499,
        ConversationStatus.DeadlineExceeded => 504,
        _ when outcome.Generation?.Status is GenerationStatus.MissingCredential or GenerationStatus.AuthenticationFailed
            or GenerationStatus.UsageRestricted or GenerationStatus.PolicyHold or GenerationStatus.LocalRateLimited or GenerationStatus.CoolingDown => 503,
        _ => 502
    });
}
