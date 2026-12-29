using System.Security.Cryptography;
using System.Text;
using Lumos.Contracts;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Lumos.Cloud;

/// <summary>Manages the lifecycle of single-use action approvals. Never stores raw tokens.</summary>
internal sealed class ActionApprovalCoordinator(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<ActionApprovalCoordinator> logger)
{
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(15);

    // --- Create ---

    /// <summary>
    /// Creates a pending approval record for an L3 capability action.
    /// <paramref name="requesterSessionIdHash"/> is a SHA-256 hash of the browser session ID; stored to
    /// prevent cross-session token use. Null only in legacy contexts without browser auth.
    /// Returns the approval ID for the owner to decide on.
    /// </summary>
    internal async Task<Guid> RequestApprovalAsync(
        string capabilityId,
        string targetDeviceId,
        IReadOnlyDictionary<string, string>? arguments,
        string? resourceIdentifier,
        string? operationName,
        string description,
        string? requesterSessionIdHash,
        string? requestCorrelationId,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var approval = new ActionApproval
        {
            Id = Guid.NewGuid(),
            TokenHash = null, // Not yet issued; set only on approval
            CapabilityId = capabilityId,
            TargetDeviceId = targetDeviceId,
            ArgumentsHash = HashArguments(arguments),
            ResourceIdentifier = resourceIdentifier ?? string.Empty,
            OperationName = operationName ?? string.Empty,
            Description = description,
            Status = ApprovalStatus.Pending,
            RequestedAtUtc = now,
            ExpiresAtUtc = now.Add(DefaultTtl),
            RequesterSessionIdHash = requesterSessionIdHash,
            RequestCorrelationId = requestCorrelationId
        };

        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IActionApprovalRepository>();
        await repo.CreateAsync(approval, cancellationToken);
        logger.LogInformation("Approval {Id} created for {Cap}", approval.Id, capabilityId);
        return approval.Id;
    }

    // --- Decide ---

    /// <summary>
    /// Owner approves a pending request. Generates a single-use token; stores only its hash.
    /// Returns (token, null) on success; (null, error) on failure.
    /// </summary>
    internal async Task<(string? Token, string? Error)> ApproveAsync(
        Guid approvalId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IActionApprovalRepository>();
        var approval = await repo.GetAsync(approvalId, cancellationToken);
        if (approval is null) return (null, "Approval not found.");
        if (approval.Status != ApprovalStatus.Pending) return (null, $"Approval is {approval.Status}.");
        if (approval.ExpiresAtUtc <= clock.GetUtcNow()) return (null, "Approval has expired.");

        // Generate and immediately hash a cryptographically random token.
        var rawToken = GenerateToken();
        var hash = HashToken(rawToken);
        await repo.ApproveAsync(approvalId, hash, clock.GetUtcNow(), cancellationToken);
        logger.LogInformation("Approval {Id} approved", approvalId);
        return (rawToken, null);
    }

    /// <summary>Owner denies a pending request.</summary>
    internal async Task<bool> DenyAsync(Guid approvalId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IActionApprovalRepository>();
        var success = await repo.DenyAsync(approvalId, clock.GetUtcNow(), cancellationToken);
        if (success) logger.LogInformation("Approval {Id} denied", approvalId);
        return success;
    }

    // --- Validate ---

    /// <summary>
    /// Validates and atomically consumes an approval token before dispatching to Agent.
    /// <paramref name="requesterSessionIdHash"/> is validated against the stored value to prevent cross-session use.
    /// Returns the approval ID on success; null with an error code on any failure.
    /// </summary>
    internal async Task<(Guid? ApprovalId, CapabilityErrorCode Error)> ValidateAndConsumeAsync(
        string rawToken,
        string capabilityId,
        string targetDeviceId,
        IReadOnlyDictionary<string, string>? arguments,
        string? resourceIdentifier,
        string? operationName,
        string? requesterSessionIdHash,
        CancellationToken cancellationToken)
    {
        var hash = HashToken(rawToken);
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IActionApprovalRepository>();
        var approval = await repo.GetByTokenHashAsync(hash, cancellationToken);
        if (approval is null) return (null, CapabilityErrorCode.ApprovalDenied);
        if (approval.IsConsumed) return (null, CapabilityErrorCode.ApprovalReplay);
        if (approval.Status == ApprovalStatus.Denied) return (null, CapabilityErrorCode.ApprovalDenied);
        if (approval.Status == ApprovalStatus.Expired || approval.ExpiresAtUtc <= clock.GetUtcNow())
            return (null, CapabilityErrorCode.ApprovalExpired);
        if (approval.Status != ApprovalStatus.Approved) return (null, CapabilityErrorCode.ApprovalRequired);

        // Validate bindings (capability, device, arguments hash).
        if (!string.Equals(approval.CapabilityId, capabilityId, StringComparison.Ordinal))
            return (null, CapabilityErrorCode.ApprovalDenied);
        if (!string.Equals(approval.TargetDeviceId, targetDeviceId, StringComparison.OrdinalIgnoreCase))
            return (null, CapabilityErrorCode.ApprovalDenied);
        if (approval.ArgumentsHash != HashArguments(arguments))
            return (null, CapabilityErrorCode.ApprovalDenied);

        // Session binding: when the approval was bound to a specific session, the same session must consume it.
        // Prevents cross-session token theft and post-logout token use.
        if (approval.RequesterSessionIdHash is not null)
        {
            if (requesterSessionIdHash is null || !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(approval.RequesterSessionIdHash),
                    Encoding.UTF8.GetBytes(requesterSessionIdHash)))
                return (null, CapabilityErrorCode.ApprovalDenied);
        }

        // Atomic consume — prevents replay.
        var consumed = await repo.ConsumeAsync(approval.Id, clock.GetUtcNow(), cancellationToken);
        if (!consumed) return (null, CapabilityErrorCode.ApprovalReplay);

        logger.LogInformation("Approval {Id} consumed for {Cap}", approval.Id, capabilityId);
        return (approval.Id, CapabilityErrorCode.None);
    }

    // --- Query ---

    /// <summary>Returns pending approvals visible to the owner.</summary>
    internal async Task<IReadOnlyList<ActionApproval>> ListPendingAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IActionApprovalRepository>();
        return await repo.ListPendingAsync(cancellationToken);
    }

    // --- Helpers ---

    internal static string? HashSessionId(string? sessionId)
    {
        if (sessionId is null) return null;
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(sessionId));
        return Convert.ToHexStringLower(bytes);
    }

    private static string GenerateToken()
    {
        Span<byte> bytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes);
    }

    private static string HashToken(string rawToken)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexStringLower(bytes);
    }

    internal static string HashArguments(IReadOnlyDictionary<string, string>? arguments)
    {
        if (arguments is null || arguments.Count == 0) return string.Empty;
        // Sort keys for deterministic hash regardless of dictionary order.
        var sorted = arguments.OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value}");
        var canonical = string.Join('&', sorted);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexStringLower(bytes);
    }
}
