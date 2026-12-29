namespace Lumos.Cloud.Configuration;

/// <summary>Explicit deployment mode. LocalDevelopment preserves loopback-only SQLite behavior.
/// Production fails closed unless all required settings are valid.</summary>
public enum DeploymentMode
{
    /// <summary>Local development: loopback-only, SQLite, no domain required.</summary>
    LocalDevelopment,
    /// <summary>Production: validated public origin, trusted proxy, SQL Server, HTTPS enforcement.</summary>
    Production
}
