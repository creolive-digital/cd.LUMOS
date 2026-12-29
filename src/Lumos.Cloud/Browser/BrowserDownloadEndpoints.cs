using Lumos.Cloud.Configuration;

namespace Lumos.Cloud;

/// <summary>
/// Public download endpoint: returns LUMOS-Setup.exe download info.
/// Available anonymously so prospective users can discover the installer.
/// Only exposed when GitHub releases URL is configured in ProductionConfiguration.
/// </summary>
internal static class BrowserDownloadEndpoints
{
    internal static void Map(WebApplication app, ProductionConfiguration? productionConfig)
    {
        // Always register — but return null URL if not configured.
        app.MapGet("/api/download/windows", (IHostEnvironment env) =>
        {
            var version = GetDeployedVersion(productionConfig);
            var releasesUrl = productionConfig?.GitHubReleasesUrl?.TrimEnd('/');
            string? downloadUrl = null;
            if (!string.IsNullOrEmpty(releasesUrl) && !string.IsNullOrEmpty(version))
                downloadUrl = $"{releasesUrl}/download/v{version}/LUMOS-Setup-{version}.exe";
            else if (!string.IsNullOrEmpty(releasesUrl))
                downloadUrl = $"{releasesUrl}/latest";
            return Results.Ok(new
            {
                version,
                downloadUrl,
                latestReleasesUrl = string.IsNullOrEmpty(releasesUrl) ? null : $"{releasesUrl}/latest",
            });
        })
        .AllowAnonymous()
        .AddEndpointFilter(NoCacheFilter);
    }

    private static string? GetDeployedVersion(ProductionConfiguration? productionConfig)
    {
        if (!string.IsNullOrWhiteSpace(productionConfig?.DeploymentVersion))
            return productionConfig.DeploymentVersion;
        return typeof(BrowserDownloadEndpoints).Assembly.GetName().Version?.ToString(3);
    }

    private static async ValueTask<object?> NoCacheFilter(
        EndpointFilterInvocationContext ctx, EndpointFilterDelegate next)
    {
        ctx.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(ctx);
    }
}
