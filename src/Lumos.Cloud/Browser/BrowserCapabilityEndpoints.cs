using System.Security.Claims;
using Lumos.Contracts;

namespace Lumos.Cloud;

/// <summary>Browser-authenticated endpoints for Windows capability dispatch and history.</summary>
internal static class BrowserCapabilityEndpoints
{
    private const int MaxRecentResults = 100;

    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/browser/capabilities").RequireAuthorization("BrowserOwner");
        group.AddEndpointFilter(NoCacheFilter);
        group.MapGet("", ListCapabilitiesAsync);
        group.MapGet("/executions", ListExecutionsAsync);
        group.MapGet("/executions/{requestId:guid}", GetExecutionAsync);
        group.MapPost("/submit", SubmitCapabilityAsync);
    }

    private static IResult ListCapabilitiesAsync(
        CapabilityCoordinator coordinator,
        string? deviceId = null)
    {
        if (deviceId is null)
        {
            // If no device specified, return an empty list; caller should specify a device.
            return Results.Ok(new { capabilities = Array.Empty<object>() });
        }
        var descriptors = coordinator.GetDeviceCapabilities(deviceId);
        var view = descriptors.Select(d => new
        {
            capabilityId = d.CapabilityId,
            displayName = d.DisplayName,
            category = d.Category,
            permissionLevel = d.PermissionLevel.ToString(),
            isAvailable = d.IsAvailable,
            unavailableReason = d.UnavailableReason
        }).ToArray();
        return Results.Ok(new { capabilities = view, deviceId });
    }

    private static IResult ListExecutionsAsync(CapabilityCoordinator coordinator)
    {
        var recent = coordinator.Recent(MaxRecentResults);
        var view = recent.Select(SnapshotView).ToArray();
        return Results.Ok(new { executions = view });
    }

    private static IResult GetExecutionAsync(Guid requestId, CapabilityCoordinator coordinator)
    {
        var snapshot = coordinator.Get(requestId);
        return snapshot is null ? Results.NotFound() : Results.Ok(SnapshotView(snapshot));
    }

    private static async Task<IResult> SubmitCapabilityAsync(
        SubmitCapabilityRequest? request,
        CapabilityCoordinator coordinator,
        ActionApprovalCoordinator? approvals,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (string.IsNullOrWhiteSpace(request.CapabilityId) || request.CapabilityId.Length > 128)
            return Results.Problem(statusCode: 400, title: "Invalid capability ID.");
        if (string.IsNullOrWhiteSpace(request.TargetDeviceId))
            return Results.Problem(statusCode: 400, title: "Target device required.");

        var now = DateTimeOffset.UtcNow;

        // If an approval token was supplied, validate and consume it before dispatching.
        // Session binding: the same browser session that requested approval must consume it.
        if (!string.IsNullOrEmpty(request.ApprovalToken) && approvals is not null)
        {
            var sessionId = user.FindFirstValue("session-id");
            var sessionIdHash = ActionApprovalCoordinator.HashSessionId(sessionId);
            var (_, err) = await approvals.ValidateAndConsumeAsync(
                request.ApprovalToken,
                request.CapabilityId,
                request.TargetDeviceId,
                request.Arguments,
                resourceIdentifier: null,
                operationName: null,
                requesterSessionIdHash: sessionIdHash,
                cancellationToken);
            if (err != CapabilityErrorCode.None)
                return Results.Problem(statusCode: 403,
                    title: $"Approval validation failed: {err}");
        }

        var capRequest = new CapabilityRequest(
            RequestId: Guid.NewGuid(),
            ProtocolVersion: Protocol.Version,
            TargetDeviceId: request.TargetDeviceId,
            CapabilityId: request.CapabilityId,
            Arguments: request.Arguments ?? new Dictionary<string, string>(),
            ApprovalToken: request.ApprovalToken,
            CreatedAtUtc: now,
            ExpiresAtUtc: now.AddMinutes(5));

        var (code, snapshot) = await coordinator.SubmitAsync(capRequest, cancellationToken);

        if (code == CapabilityErrorCode.None && snapshot is not null)
            return Results.Accepted($"/api/browser/capabilities/executions/{capRequest.RequestId}", SnapshotView(snapshot));

        var status = code switch
        {
            CapabilityErrorCode.AgentOffline => 503,
            CapabilityErrorCode.PolicyDisabled => 503,
            CapabilityErrorCode.ApprovalRequired => 202,
            _ => 400
        };
        return Results.Problem(statusCode: status, title: code.ToString());
    }

    private static object SnapshotView(CapabilitySnapshot s) => new
    {
        requestId = s.Request.RequestId,
        capabilityId = s.Request.CapabilityId,
        targetDeviceId = s.Request.TargetDeviceId,
        status = s.Status.ToString(),
        payload = s.Result?.Payload,
        errorCode = s.Result?.ErrorCode.ToString(),
        createdAtUtc = s.Request.CreatedAtUtc,
        completedAtUtc = s.Result?.CompletedAtUtc
    };

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}

/// <summary>Request DTO for submitting a capability to a device.</summary>
internal sealed record SubmitCapabilityRequest
{
    public string CapabilityId { get; init; } = string.Empty;
    public string TargetDeviceId { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string>? Arguments { get; init; }
    public string? ApprovalToken { get; init; }
}
