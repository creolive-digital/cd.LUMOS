using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumos.Persistence;

/// <summary>Validated persistence configuration. Loaded from LUMOS_DB_CONFIG env var (path to JSON) or config/persistence.json.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PersistenceConfiguration
{
    private static readonly JsonSerializerOptions s_opts = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
    };

    /// <summary>"sqlite" or "sqlserver". Defaults to "sqlite".</summary>
    [JsonPropertyName("provider")]
    public string Provider { get; init; } = "sqlite";

    /// <summary>Provider connection string. {userDataDir} is replaced with the LUMOS data directory.</summary>
    [JsonPropertyName("connectionString")]
    public string ConnectionString { get; init; } = "Data Source={userDataDir}/lumos.db";

    /// <summary>Maximum persisted conversations (1–10000).</summary>
    [JsonPropertyName("maxConversations")]
    public int MaxConversations { get; init; } = 1000;

    /// <summary>Maximum messages per conversation (1–5000).</summary>
    [JsonPropertyName("maxMessagesPerConversation")]
    public int MaxMessagesPerConversation { get; init; } = 500;

    /// <summary>Maximum memory records (1–100000).</summary>
    [JsonPropertyName("maxMemoryRecords")]
    public int MaxMemoryRecords { get; init; } = 10000;

    /// <summary>Directory for database backups. {userDataDir} is replaced.</summary>
    [JsonPropertyName("backupDirectory")]
    public string BackupDirectory { get; init; } = "{userDataDir}/backups";

    /// <summary>
    /// Whether to automatically apply pending EF Core migrations on startup.
    /// The app always migrates when persistence is configured; this field exists
    /// for compatibility with deployment configs that set it explicitly.
    /// </summary>
    [JsonPropertyName("autoMigrate")]
    public bool AutoMigrate { get; init; } = true;

    /// <summary>Resolves {userDataDir} to the LUMOS application data directory outside the repository.</summary>
    public static string ResolveUserDataDir()
        => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LUMOS");

    /// <summary>Returns the connection string with {userDataDir} replaced.</summary>
    public string ResolvedConnectionString => ConnectionString.Replace("{userDataDir}", ResolveUserDataDir());

    /// <summary>Returns the backup directory with {userDataDir} replaced.</summary>
    public string ResolvedBackupDirectory => BackupDirectory.Replace("{userDataDir}", ResolveUserDataDir());

    /// <summary>Validates all bounds; throws <see cref="InvalidOperationException"/> on failure.</summary>
    public void Validate()
    {
        if (Provider is not "sqlite" and not "sqlserver")
            throw new InvalidOperationException($"Persistence provider must be 'sqlite' or 'sqlserver', got '{Provider}'.");
        if (string.IsNullOrWhiteSpace(ConnectionString))
            throw new InvalidOperationException("ConnectionString must not be empty.");
        if (MaxConversations is < 1 or > 10000)
            throw new InvalidOperationException("maxConversations must be 1–10000.");
        if (MaxMessagesPerConversation is < 1 or > 5000)
            throw new InvalidOperationException("maxMessagesPerConversation must be 1–5000.");
        if (MaxMemoryRecords is < 1 or > 100000)
            throw new InvalidOperationException("maxMemoryRecords must be 1–100000.");
    }

    /// <summary>Loads from path; returns default SQLite config if file not found.</summary>
    public static async Task<PersistenceConfiguration> LoadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return new();
        await using var stream = File.OpenRead(path);
        var config = await JsonSerializer.DeserializeAsync<PersistenceConfiguration>(stream, s_opts, cancellationToken)
            ?? throw new InvalidOperationException("persistence.json deserialized as null.");
        config.Validate();
        return config;
    }
}
