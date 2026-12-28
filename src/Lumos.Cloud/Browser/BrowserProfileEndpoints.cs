using System.Security.Claims;
using Lumos.Persistence.Entities;
using Lumos.Persistence.Repositories;

namespace Lumos.Cloud;

/// <summary>Owner profile REST endpoints. All mutations require antiforgery; GET is read-only.</summary>
internal static class BrowserProfileEndpoints
{
    internal static void Map(WebApplication app)
    {
        var group = app.MapGroup("/api/browser/profile").RequireAuthorization("BrowserOwner");
        group.AddEndpointFilter(NoCacheFilter);
        group.MapGet("", GetAsync);
        group.MapPut("", UpdateAsync);
    }

    private static async Task<IResult> GetAsync(
        IOwnerProfileRepository profiles, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetAsync(cancellationToken);
        if (profile is null) return Results.Ok(new OwnerProfileDto());
        return Results.Ok(OwnerProfileDto.FromEntity(profile));
    }

    private static async Task<IResult> UpdateAsync(
        OwnerProfileUpdateRequest? request,
        IOwnerProfileRepository profiles,
        ClaimsPrincipal user,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!BrowserEndpoints.IsAntiforgeryValid(context, user))
            return Results.Problem(statusCode: 403, title: "Antiforgery validation failed.");
        if (request is null) return Results.Problem(statusCode: 400, title: "Request body required.");
        if (!request.IsValid()) return Results.Problem(statusCode: 400, title: "Invalid profile data.");

        var now = DateTimeOffset.UtcNow;
        var existing = await profiles.GetAsync(cancellationToken) ?? new OwnerProfile
        {
            Id = Guid.NewGuid(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        existing.DisplayName = request.DisplayName ?? existing.DisplayName;
        existing.PreferredLanguage = request.PreferredLanguage ?? existing.PreferredLanguage;
        existing.ResponseStyle = request.ResponseStyle ?? existing.ResponseStyle;
        existing.PreferredAvatar = request.PreferredAvatar ?? existing.PreferredAvatar;
        existing.TimeZoneId = request.TimeZoneId ?? existing.TimeZoneId;
        existing.ExplicitPreferences = request.ExplicitPreferences ?? existing.ExplicitPreferences;
        existing.MemoryEnabled = request.MemoryEnabled ?? existing.MemoryEnabled;
        existing.ConversationRetentionDays = request.ConversationRetentionDays ?? existing.ConversationRetentionDays;
        existing.UpdatedAtUtc = now;
        var updated = existing;

        var saved = await profiles.UpsertAsync(updated, cancellationToken);
        return Results.Ok(OwnerProfileDto.FromEntity(saved));
    }

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        ctx.HttpContext.Response.Headers.Pragma = "no-cache";
        return await next(ctx);
    }
}

/// <summary>Public DTO for owner profile; never includes credentials.</summary>
internal sealed record OwnerProfileDto
{
    public string DisplayName { get; init; } = "Owner";
    public string PreferredLanguage { get; init; } = "en";
    public string ResponseStyle { get; init; } = "conversational";
    public string? PreferredAvatar { get; init; }
    public string? TimeZoneId { get; init; }
    public string? ExplicitPreferences { get; init; }
    public bool MemoryEnabled { get; init; } = true;
    public int ConversationRetentionDays { get; init; } = 365;
    public DateTimeOffset? UpdatedAtUtc { get; init; }

    public static OwnerProfileDto FromEntity(OwnerProfile p) => new()
    {
        DisplayName = p.DisplayName,
        PreferredLanguage = p.PreferredLanguage,
        ResponseStyle = p.ResponseStyle,
        PreferredAvatar = p.PreferredAvatar,
        TimeZoneId = p.TimeZoneId,
        ExplicitPreferences = p.ExplicitPreferences,
        MemoryEnabled = p.MemoryEnabled,
        ConversationRetentionDays = p.ConversationRetentionDays,
        UpdatedAtUtc = p.UpdatedAtUtc
    };
}

/// <summary>Mutable fields for profile update. All fields are optional (patch semantics).</summary>
internal sealed record OwnerProfileUpdateRequest
{
    public string? DisplayName { get; init; }
    public string? PreferredLanguage { get; init; }
    public string? ResponseStyle { get; init; }
    public string? PreferredAvatar { get; init; }
    public string? TimeZoneId { get; init; }
    public string? ExplicitPreferences { get; init; }
    public bool? MemoryEnabled { get; init; }
    public int? ConversationRetentionDays { get; init; }

    public bool IsValid() =>
        (DisplayName is null || DisplayName.Length <= 100) &&
        (PreferredLanguage is null || PreferredLanguage.Length <= 20) &&
        (ResponseStyle is null || ResponseStyle.Length <= 50) &&
        (PreferredAvatar is null || PreferredAvatar.Length <= 50) &&
        (TimeZoneId is null || TimeZoneId.Length <= 100) &&
        (ExplicitPreferences is null || ExplicitPreferences.Length <= 4096) &&
        (ConversationRetentionDays is null or >= 1 and <= 3650);
}
