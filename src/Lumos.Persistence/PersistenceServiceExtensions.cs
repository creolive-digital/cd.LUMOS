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

    /// <summary>Runs EnsureCreated for SQLite (dev) or idempotent schema upgrade for SQL Server (production).</summary>
    public static async Task InitializeDatabaseAsync(LumosDbContext context, string provider, CancellationToken cancellationToken = default)
    {
        if (provider == "sqlite")
        {
            await context.Database.EnsureCreatedAsync(cancellationToken);
            return;
        }

        // SQL Server: the AddDevicePairing and AddUserAccounts migrations were generated against
        // SQLite and try to AlterColumn from nvarchar→TEXT, which fails on SQL Server. Skip
        // MigrateAsync entirely and use idempotent raw SQL that works with the existing schema.
        await ApplySqlServerSchemaUpgradesAsync(context, cancellationToken);
    }

    /// <summary>Applies Milestone 2/2+ schema additions idempotently on SQL Server.
    /// Called after MigrateAsync which applies InitialCreate (SQL Server-native).</summary>
    public static async Task ApplySqlServerSchemaUpgradesAsync(LumosDbContext context, CancellationToken ct)
    {
        // Idempotent: each statement checks IF NOT EXISTS before acting.
        // Assumes InitialCreate tables already exist (created by v1.1.1 MigrateAsync).
        const string sql = """
            -- Ensure __EFMigrationsHistory has InitialCreate entry
            IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20261229052310_InitialCreate')
                INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ('20261229052310_InitialCreate', '10.0.0');

            -- Milestone 2: DevicePairingCodes
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'DevicePairingCodes')
            BEGIN
                CREATE TABLE [DevicePairingCodes] (
                    [Id] uniqueidentifier NOT NULL,
                    [Code] nvarchar(16) NOT NULL,
                    [CreatedAtUtc] datetimeoffset NOT NULL,
                    [ExpiresAtUtc] datetimeoffset NOT NULL,
                    [IsUsed] bit NOT NULL,
                    [UsedAtUtc] datetimeoffset NULL,
                    [PairedDeviceId] nvarchar(64) NULL,
                    CONSTRAINT [PK_DevicePairingCodes] PRIMARY KEY ([Id])
                );
                CREATE UNIQUE INDEX [IX_DevicePairingCodes_Code] ON [DevicePairingCodes] ([Code]);
                CREATE INDEX [IX_DevicePairingCodes_ExpiresAtUtc] ON [DevicePairingCodes] ([ExpiresAtUtc]);
                CREATE INDEX [IX_DevicePairingCodes_IsUsed] ON [DevicePairingCodes] ([IsUsed]);
            END;

            -- Milestone 2: RegisteredDevices
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'RegisteredDevices')
            BEGIN
                CREATE TABLE [RegisteredDevices] (
                    [Id] uniqueidentifier NOT NULL,
                    [DeviceId] nvarchar(64) NOT NULL,
                    [Name] nvarchar(200) NOT NULL,
                    [TokenHash] nvarchar(128) NOT NULL,
                    [RegisteredAtUtc] datetimeoffset NOT NULL,
                    [LastSeenAtUtc] datetimeoffset NULL,
                    [IsRevoked] bit NOT NULL,
                    [RevokedAtUtc] datetimeoffset NULL,
                    [UserId] uniqueidentifier NULL,
                    CONSTRAINT [PK_RegisteredDevices] PRIMARY KEY ([Id])
                );
                CREATE UNIQUE INDEX [IX_RegisteredDevices_DeviceId] ON [RegisteredDevices] ([DeviceId]);
                CREATE UNIQUE INDEX [IX_RegisteredDevices_TokenHash] ON [RegisteredDevices] ([TokenHash]);
                CREATE INDEX [IX_RegisteredDevices_IsRevoked] ON [RegisteredDevices] ([IsRevoked]);
                CREATE INDEX [IX_RegisteredDevices_UserId] ON [RegisteredDevices] ([UserId]);
            END;

            -- Milestone 2+: UserAccounts
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = 'UserAccounts')
            BEGIN
                CREATE TABLE [UserAccounts] (
                    [Id] uniqueidentifier NOT NULL,
                    [Email] nvarchar(256) NOT NULL,
                    [DisplayName] nvarchar(100) NOT NULL,
                    [PasswordHash] nvarchar(128) NOT NULL,
                    [PasswordSalt] nvarchar(64) NOT NULL,
                    [IsOwner] bit NOT NULL,
                    [CreatedAtUtc] datetimeoffset NOT NULL,
                    [LastLoginAtUtc] datetimeoffset NULL,
                    [IsDisabled] bit NOT NULL,
                    CONSTRAINT [PK_UserAccounts] PRIMARY KEY ([Id])
                );
                CREATE UNIQUE INDEX [IX_UserAccounts_Email] ON [UserAccounts] ([Email]);
                CREATE INDEX [IX_UserAccounts_IsOwner] ON [UserAccounts] ([IsOwner]);
            END;

            -- Add UserId columns to Conversations and MemoryRecords if missing
            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'Conversations' AND COLUMN_NAME = 'UserId')
                ALTER TABLE [Conversations] ADD [UserId] uniqueidentifier NULL;

            IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'MemoryRecords' AND COLUMN_NAME = 'UserId')
            BEGIN
                ALTER TABLE [MemoryRecords] ADD [UserId] uniqueidentifier NULL;
                CREATE INDEX [IX_MemoryRecords_UserId] ON [MemoryRecords] ([UserId]);
            END;

            -- FK: RegisteredDevices.UserId → UserAccounts.Id
            IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_RegisteredDevices_UserAccounts_UserId')
                ALTER TABLE [RegisteredDevices] ADD CONSTRAINT [FK_RegisteredDevices_UserAccounts_UserId]
                    FOREIGN KEY ([UserId]) REFERENCES [UserAccounts] ([Id]) ON DELETE SET NULL;

            -- FK: Conversations.UserId → UserAccounts.Id
            IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_Conversations_UserAccounts_UserId')
                ALTER TABLE [Conversations] ADD CONSTRAINT [FK_Conversations_UserAccounts_UserId]
                    FOREIGN KEY ([UserId]) REFERENCES [UserAccounts] ([Id]) ON DELETE SET NULL;

            -- Mark SQLite migrations as applied so EF doesn't try to run them
            IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20261229113327_AddDevicePairing')
                INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ('20261229113327_AddDevicePairing', '10.0.0');
            IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = '20261229142454_AddUserAccounts')
                INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ('20261229142454_AddUserAccounts', '10.0.0');
            """;

        await context.Database.ExecuteSqlRawAsync(sql, ct);
    }
}
