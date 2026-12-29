using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Lumos.Contracts;
using Lumos.Persistence.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace Lumos.Cloud;

/// <summary>
/// Device pairing and persistent device management endpoints (Milestone 2).
/// Pairing codes let new devices self-register without manual env-var configuration.
/// </summary>
internal static class BrowserPairingEndpoints
{
    private const int CodeLength = 8;
    private const int PairingExpiryMinutes = 15;
    private static readonly char[] CodeChars = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();

    internal static void Map(WebApplication app)
    {
        // Owner-authenticated: pairing management
        var browser = app.MapGroup("/api/browser").RequireAuthorization("BrowserOwner");
        browser.AddEndpointFilter(NoCacheFilter);
        browser.MapPost("/pairing/create", CreatePairingCodeAsync);
        browser.MapGet("/registered-devices", ListRegisteredDevicesAsync);
        browser.MapDelete("/registered-devices/{id:guid}", RevokeDeviceAsync);

        // Unauthenticated: device self-registration using a valid pairing code.
        // Pairing transmits a bearer token; require HTTPS or localhost.
        app.MapPost("/api/devices/pair", PairDeviceAsync)
           .AddEndpointFilter(RequireHttpsOrLocalhostFilter)
           .AddEndpointFilter(NoCacheFilter);
    }

    private static async Task<IResult> CreatePairingCodeAsync(
        ClaimsPrincipal user, HttpContext context,
        IDevicePairingRepository pairingRepo,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");

        var now = clock.GetUtcNow();
        var code = GenerateCode();
        var record = await pairingRepo.CreateAsync(code, now, now.AddMinutes(PairingExpiryMinutes), cancellationToken);
        return Results.Ok(new { pairingCode = record.Code, expiresAtUtc = record.ExpiresAtUtc });
    }

    private static async Task<IResult> ListRegisteredDevicesAsync(
        IRegisteredDeviceRepository deviceRepo,
        TaskCoordinator tasks,
        CancellationToken cancellationToken)
    {
        var devices = await deviceRepo.ListAsync(cancellationToken: cancellationToken);
        var connectedIds = tasks.Agents().Select(a => a.DeviceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var view = devices.Select(d => new
        {
            id = d.Id,
            deviceId = d.DeviceId,
            name = d.Name,
            isOnline = connectedIds.Contains(d.DeviceId) && !d.IsRevoked,
            isRevoked = d.IsRevoked,
            registeredAtUtc = d.RegisteredAtUtc,
            lastSeenAtUtc = d.LastSeenAtUtc,
        }).ToArray();
        return Results.Ok(new { devices = view });
    }

    private static async Task<IResult> RevokeDeviceAsync(
        Guid id,
        ClaimsPrincipal user, HttpContext context,
        IRegisteredDeviceRepository deviceRepo,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");

        var revoked = await deviceRepo.RevokeAsync(id, clock.GetUtcNow(), cancellationToken);
        return revoked ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> PairDeviceAsync(
        [FromBody] PairDeviceRequest? request,
        IDevicePairingRepository pairingRepo,
        IRegisteredDeviceRepository deviceRepo,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (string.IsNullOrWhiteSpace(request.PairingCode) || request.PairingCode.Length > 16)
            return Results.Problem(statusCode: 400, title: "Invalid pairing code.");
        if (!ProtocolRules.IsDeviceId(request.DeviceId))
            return Results.Problem(statusCode: 400, title: "Invalid device ID.");
        if (string.IsNullOrWhiteSpace(request.DeviceName) || request.DeviceName.Length > 200)
            return Results.Problem(statusCode: 400, title: "Device name required (max 200 chars).");

        var now = clock.GetUtcNow();
        var codeNormalized = request.PairingCode.Trim().ToUpperInvariant().Replace("-", "").Replace(" ", "");

        var code = await pairingRepo.FindValidAsync(codeNormalized, now, cancellationToken);
        if (code is null)
            return Results.Problem(statusCode: 400, title: "Pairing code is invalid, expired, or already used.");

        // Check if device ID is already registered (must not collide with existing active registration).
        var existing = await deviceRepo.FindByDeviceIdAsync(request.DeviceId, cancellationToken);
        if (existing is not null && !existing.IsRevoked)
            return Results.Problem(statusCode: 409, title: "A device with that ID is already registered. Revoke it first.");

        // Generate a cryptographically random 32-byte bearer token.
        var tokenBytes = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(tokenBytes);
        var tokenHash = LocalCredentials.HashToken(token);

        // Register the device.
        await deviceRepo.RegisterAsync(request.DeviceId, request.DeviceName, tokenHash, now, cancellationToken);

        // Consume the pairing code.
        await pairingRepo.ConsumeAsync(code.Id, request.DeviceId, now, cancellationToken);

        // Return the token ONCE — the device must store it immediately.
        return Results.Ok(new
        {
            deviceId = request.DeviceId,
            deviceName = request.DeviceName,
            deviceToken = token,
            registeredAtUtc = now,
        });
    }

    private static string GenerateCode()
    {
        // Generate an 8-char alphanumeric code using a cryptographically safe source.
        var bytes = RandomNumberGenerator.GetBytes(CodeLength);
        return new string(bytes.Select(b => CodeChars[b % CodeChars.Length]).ToArray());
    }

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }

    private static async ValueTask<object?> RequireHttpsOrLocalhostFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        var context = ctx.HttpContext;
        // Allow HTTPS (enforced by TLS or trusted reverse proxy) or loopback (physical localhost).
        // Pairing tokens must never travel over a plain HTTP connection to a remote origin.
        if (!context.Request.IsHttps && !System.Net.IPAddress.IsLoopback(context.Connection.RemoteIpAddress ?? System.Net.IPAddress.None))
            return Results.Problem(statusCode: 426, title: "Pairing requires HTTPS or a loopback connection.");
        return await next(ctx);
    }
}

/// <summary>Request body for device self-registration via pairing code.</summary>
internal sealed record PairDeviceRequest
{
    public string PairingCode { get; init; } = string.Empty;
    public string DeviceId { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
}
