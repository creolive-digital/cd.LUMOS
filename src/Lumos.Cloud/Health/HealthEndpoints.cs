using Lumos.Brain;
using Lumos.Cloud.Configuration;
using Lumos.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Lumos.Cloud.Health;

/// <summary>
/// Production-safe health and readiness endpoints.
/// Never exposes API keys, connection strings, passwords or private conversation data.
/// Health checks do not trigger billable Gemini requests.
/// </summary>
internal static class HealthEndpoints
{
    internal static void Map(WebApplication app, ProductionConfiguration? productionConfig = null)
    {
        // Public liveness — returns 200 if the process is running.
        app.MapGet("/health/live", () => Results.Ok(new { status = "alive" })).AllowAnonymous();

        // Public readiness — returns 200 when all required components are initialized.
        app.MapGet("/health/ready", (HttpContext ctx) =>
        {
            var brain = ctx.RequestServices.GetService<BrainRuntime>();
            var ready = brain is not null;
            if (!ready)
                return Results.Problem(statusCode: 503, title: "Service not ready.");
            return Results.Ok(new { status = "ready" });
        }).AllowAnonymous();

        // Owner-authenticated status — returns bounded component health details.
        app.MapGet("/health/status", (HttpContext ctx) =>
        {
            var tasks = ctx.RequestServices.GetRequiredService<TaskCoordinator>();
            var brain = ctx.RequestServices.GetRequiredService<BrainRuntime>();
            var persistenceConfig = ctx.RequestServices.GetService<PersistenceConfiguration>();
            var prodConfig = ctx.RequestServices.GetService<ProductionConfiguration>() ?? productionConfig;

            var version = prodConfig?.DeploymentVersion ?? "dev";
            var providerStatus = new { configured = brain.Providers is not null };

            var status = new
            {
                version,
                activeAgents = tasks.Agents().Length,
                providerStatus,
                persistenceEnabled = persistenceConfig is not null,
                schedulerEnabled = prodConfig?.SchedulerEnabled ?? true,
            };
            return Results.Ok(status);
        }).RequireAuthorization("Owner");

        // Owner-authenticated liveness + DB connectivity probe (no Gemini call).
        app.MapGet("/health/db", async (HttpContext ctx, CancellationToken cancellationToken) =>
        {
            var persistenceConfig = ctx.RequestServices.GetService<PersistenceConfiguration>();
            if (persistenceConfig is null)
                return Results.Ok(new { status = "skipped", reason = "persistence not configured" });
            try
            {
                var scopeFactory = ctx.RequestServices.GetRequiredService<IServiceScopeFactory>();
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<LumosDbContext>();
                var canConnect = await db.Database.CanConnectAsync(cancellationToken);
                return canConnect
                    ? Results.Ok(new { status = "connected", provider = persistenceConfig.Provider })
                    : Results.Problem(statusCode: 503, title: "Database unreachable.");
            }
            catch (Exception)
            {
                return Results.Problem(statusCode: 503, title: "Database probe failed.");
            }
        }).RequireAuthorization("Owner");
    }
}
