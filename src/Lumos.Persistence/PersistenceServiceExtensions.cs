using Lumos.Persistence.Repositories;
using Lumos.Persistence.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Lumos.Persistence;

/// <summary>DI registration helpers for Lumos.Persistence.</summary>
public static class PersistenceServiceExtensions
{
    /// <summary>
    /// Registers LumosDbContext with the provider selected by <paramref name="config"/>,
    /// plus repository and search service singletons.
    /// </summary>
    public static IServiceCollection AddLumosPersistence(
        this IServiceCollection services, PersistenceConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();

        var connectionString = config.ResolvedConnectionString;

        if (config.Provider == "sqlite")
        {
            var dir = Path.GetDirectoryName(connectionString.Replace("Data Source=", "").Split(';')[0]);
            if (dir is not null && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            services.AddDbContext<LumosDbContext>(opts =>
                opts.UseSqlite(connectionString)
                    .ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning)));
        }
        else
        {
            services.AddDbContext<LumosDbContext>(opts =>
                opts.UseSqlServer(connectionString)
                    .ConfigureWarnings(w => w.Log(RelationalEventId.PendingModelChangesWarning)));
        }

        // Phase 04 repositories
        services.AddScoped<IOwnerProfileRepository, OwnerProfileRepository>();
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IMemoryRepository, MemoryRepository>();
        services.AddScoped<MemorySearchService>();

        // Phase 05 repositories
        services.AddScoped<ISchedulerRepository, SchedulerRepository>();
        services.AddScoped<ICapabilityExecutionRepository, CapabilityExecutionRepository>();
        services.AddScoped<IActionApprovalRepository, ActionApprovalRepository>();
        services.AddScoped<IWorkflowRepository, WorkflowRepository>();

        // Milestone 2: device pairing
        services.AddScoped<IRegisteredDeviceRepository, RegisteredDeviceRepository>();
        services.AddScoped<IDevicePairingRepository, DevicePairingRepository>();

        // Milestone 2+: user accounts
        services.AddScoped<IUserAccountRepository, UserAccountRepository>();

        return services;
    }

    /// <summary>Runs EnsureCreated for SQLite (dev) or Migrate for SQL Server (production).</summary>
    public static async Task InitializeDatabaseAsync(LumosDbContext context, string provider, CancellationToken cancellationToken = default)
    {
        if (provider == "sqlite")
            await context.Database.EnsureCreatedAsync(cancellationToken);
        else
            await context.Database.MigrateAsync(cancellationToken);
    }
}
