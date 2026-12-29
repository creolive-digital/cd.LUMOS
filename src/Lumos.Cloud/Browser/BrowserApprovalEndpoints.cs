using System.Security.Claims;
using Lumos.Contracts;
using Lumos.Persistence.Repositories;

namespace Lumos.Cloud;

/// <summary>Browser-authenticated endpoints for L3 action approval lifecycle management.</summary>
internal static class BrowserApprovalEndpoints
{
    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/browser/approvals").RequireAuthorization("BrowserOwner");
        group.AddEndpointFilter(NoCacheFilter);
        group.MapGet("", ListPendingAsync);
        group.MapGet("/recent", ListRecentAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPost("/{id:guid}/approve", ApproveAsync);
        group.MapPost("/{id:guid}/deny", DenyAsync);
        group.MapPost("", RequestApprovalAsync);
    }

    private static async Task<IResult> ListPendingAsync(
        ActionApprovalCoordinator coordinator, CancellationToken cancellationToken)
    {
        var pending = await coordinator.ListPendingAsync(cancellationToken);
        return Results.Ok(new { approvals = pending.Select(ApprovalView).ToArray() });
    }

    private static async Task<IResult> ListRecentAsync(
        IActionApprovalRepository repo,
        int limit = 50, CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 200);
        var recent = await repo.ListRecentAsync(limit, cancellationToken);
        return Results.Ok(new { approvals = recent.Select(ApprovalView).ToArray() });
    }

    private static async Task<IResult> GetAsync(
        Guid id, IActionApprovalRepository repo, CancellationToken cancellationToken)
    {
        var approval = await repo.GetAsync(id, cancellationToken);
        return approval is null ? Results.NotFound() : Results.Ok(ApprovalView(approval));
    }

    private static async Task<IResult> RequestApprovalAsync(
        RequestApprovalBody? request,
        ActionApprovalCoordinator coordinator,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (string.IsNullOrWhiteSpace(request.CapabilityId) || request.CapabilityId.Length > 128)
            return Results.Problem(statusCode: 400, title: "Invalid capability ID.");
        if (string.IsNullOrWhiteSpace(request.TargetDeviceId))
            return Results.Problem(statusCode: 400, title: "Target device required.");
        if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Length > 500)
            return Results.Problem(statusCode: 400, title: "Description required (max 500 chars).");

        // Bind approval to the requesting browser session to prevent cross-session token use.
        var sessionId = user.FindFirstValue("session-id");
        var sessionIdHash = ActionApprovalCoordinator.HashSessionId(sessionId);

        var correlationId = request.CorrelationId;
        if (correlationId is not null && correlationId.Length > 128)
            correlationId = null; // Ignore oversized correlation IDs.

        var approvalId = await coordinator.RequestApprovalAsync(
            request.CapabilityId,
            request.TargetDeviceId,
            request.Arguments,
            request.ResourceIdentifier,
            request.OperationName,
            request.Description,
            sessionIdHash,
            correlationId,
            cancellationToken);

        return Results.Created($"/api/browser/approvals/{approvalId}", new { approvalId, status = "Pending" });
    }

    private static async Task<IResult> ApproveAsync(
        Guid id,
        ActionApprovalCoordinator coordinator,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");

        var (token, error) = await coordinator.ApproveAsync(id, cancellationToken);
        if (token is null) return Results.Problem(statusCode: 409, title: error ?? "Cannot approve.");
        // Return the single-use token to the owner for use in the capability submit request.
        return Results.Ok(new { approvalId = id, approvalToken = token });
    }

    private static async Task<IResult> DenyAsync(
        Guid id,
        ActionApprovalCoordinator coordinator,
        ClaimsPrincipal user, HttpContext context, CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");

        var denied = await coordinator.DenyAsync(id, cancellationToken);
        return denied ? Results.NoContent() : Results.Problem(statusCode: 409, title: "Cannot deny.");
    }

    private static object ApprovalView(Lumos.Persistence.Entities.ActionApproval a) => new
    {
        id = a.Id,
        capabilityId = a.CapabilityId,
        targetDeviceId = a.TargetDeviceId,
        description = a.Description,
        status = a.Status.ToString(),
        isConsumed = a.IsConsumed,
        requestedAtUtc = a.RequestedAtUtc,
        expiresAtUtc = a.ExpiresAtUtc,
        decidedAtUtc = a.DecidedAtUtc
    };

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}

/// <summary>Request body to create a pending approval request.</summary>
internal sealed record RequestApprovalBody
{
    public string CapabilityId { get; init; } = string.Empty;
    public string TargetDeviceId { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string>? Arguments { get; init; }
    public string? ResourceIdentifier { get; init; }
    public string? OperationName { get; init; }
    /// <summary>Optional idempotency key (max 128 chars); stored but not enforced server-side for dedup.</summary>
    public string? CorrelationId { get; init; }
}
