using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Lumos.Contracts;

namespace Lumos.Brain;

/// <summary>Small hard-bounded orchestration policies, separate from conversation lifetime.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ToolOptions
{
    /// <summary>Maximum distinct executions per message,1–3.</summary>
    public int MaxExecutions { get; init; } = 3;
    /// <summary>Maximum logical model rounds,1–4.</summary>
    public int MaxModelRounds { get; init; } = 4;
    /// <summary>Whole orchestration budget,100–120000 ms, also bounded by conversation token.</summary>
    public int OperationTimeoutMilliseconds { get; init; } = 20000;
    /// <summary>Per-tool deadline,100–10000 ms.</summary>
    public int ToolTimeoutMilliseconds { get; init; } = 5000;

    /// <summary>Rejects unsafe limits without I/O.</summary>
    /// <exception cref="InvalidOperationException">Fixed safe error.</exception>
    public void Validate()
    {
        if (MaxExecutions is < 1 or > 3 || MaxModelRounds is < 1 or > 4
            || OperationTimeoutMilliseconds is < 100 or > 120000 || ToolTimeoutMilliseconds is < 100 or > 10000)
            throw new InvalidOperationException("Invalid tool configuration.");
    }
}

/// <summary>Trusted explicit registrations and strict JSON-to-typed argument binding.</summary>
public interface IToolRegistry
{
    /// <summary>Immutable reviewed definitions, without credentials.</summary>
    IReadOnlyList<ToolDefinition> Definitions { get; }
    /// <summary>Finds only exact registered names.</summary>
    /// <param name="name">Untrusted function name.</param>
    /// <returns>Definition or null.</returns>
    ToolDefinition? Find(string? name);
    /// <summary>Validates the closed schema before constructing typed input; never executes JSON.</summary>
    /// <param name="name">Registered name.</param>
    /// <param name="arguments">Untrusted bounded object.</param>
    /// <param name="bound">Typed arguments only on success.</param>
    /// <returns>False for unexpected/duplicate properties or invalid types.</returns>
    bool TryBind(string name, JsonElement arguments, out ToolArguments bound);
}

/// <summary>Immutable reviewed allowlist; Codex metadata/proposals require separate explicit opt-in.</summary>
public sealed class ToolRegistry : IToolRegistry
{
    private const string DevicePattern = "^[A-Za-z0-9._-]{1,64}$";
    private readonly Dictionary<string, ToolDefinition> _definitions;
    /// <inheritdoc />
    public IReadOnlyList<ToolDefinition> Definitions { get; }

    /// <summary>Copies and validates registrations, including duplicate/allowlist/schema/output/location checks.</summary>
    /// <param name="definitions">At most six trusted reviewed definitions.</param>
    /// <exception cref="InvalidOperationException">Invalid or duplicate registration; no supplied values echoed.</exception>
    public ToolRegistry(IEnumerable<ToolDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var copy = definitions.Take(7).ToArray();
        if (copy.Length > 6 || copy.Any(d => !ValidDefinition(d))
            || copy.Select(d => d.Name).Distinct(StringComparer.Ordinal).Count() != copy.Length)
            throw new InvalidOperationException("Invalid tool registration.");
        _definitions = copy.Select(d => d with { InputSchema = new(
            new ReadOnlyDictionary<string, ToolArgumentSchema>(new Dictionary<string, ToolArgumentSchema>(d.InputSchema.Properties, StringComparer.Ordinal)),
            Array.AsReadOnly(d.InputSchema.Required.ToArray())) }).ToDictionary(d => d.Name, StringComparer.Ordinal);
        Definitions = Array.AsReadOnly(_definitions.Values.OrderBy(d => d.Name).ToArray());
    }

    /// <summary>Builds the initial explicit read-only registrations without I/O.</summary>
    /// <param name="timeoutMilliseconds">Per-tool bounded budget.</param>
    /// <returns>Immutable discovery and ping registry.</returns>
    public static ToolRegistry CreateDefault(int timeoutMilliseconds = 5000) => new(
    [
        new(ToolNames.ListConnectedDevices, "List currently connected authorized device IDs and connectivity flags.",
            new(new Dictionary<string, ToolArgumentSchema>(), []), ToolOutputContract.ConnectedDevices, "Owner", ToolRisk.ReadOnly,
            timeoutMilliseconds, ToolExecutionLocation.Cloud, true),
        new(ToolNames.SystemPing, "Send the existing harmless system.ping to one registered device; report only verified correlated pong.",
            new(new Dictionary<string, ToolArgumentSchema> { ["targetDeviceId"] = new(1, 64, DevicePattern) }, ["targetDeviceId"]),
            ToolOutputContract.PingReceipt, "Owner", ToolRisk.ReadOnly, timeoutMilliseconds, ToolExecutionLocation.Agent, true)
    ]);

    /// <inheritdoc />
    public ToolDefinition? Find(string? name) => name is not null && _definitions.TryGetValue(name, out var definition) ? definition : null;

    /// <inheritdoc />
    public bool TryBind(string name, JsonElement arguments, out ToolArguments bound)
    {
        bound = new();
        if (Find(name) is null || arguments.ValueKind != JsonValueKind.Object
            || arguments.GetRawText().Length > (name == ToolNames.CodexReview ? 8192 : 4096)) return false;
        if (CodexName(name)) return BindCodex(name, arguments, out bound);
        var properties = arguments.EnumerateObject().ToArray();
        if (name == ToolNames.ListConnectedDevices) return properties.Length == 0;
        if (properties.Length != 1 || properties[0].Name != "targetDeviceId" || properties[0].Value.ValueKind != JsonValueKind.String
            || !ProtocolRules.IsDeviceId(properties[0].Value.GetString())) return false;
        bound = new(properties[0].Value.GetString());
        return true;
    }

    internal static bool KnownName(string? name) => name is ToolNames.ListConnectedDevices or ToolNames.SystemPing || CodexName(name);

    /// <summary>Adds separately opted-in metadata/proposal functions; approval and cancellation are never model tools.</summary>
    /// <param name="timeoutMilliseconds">Bounded short metadata/proposal budget.</param>
    /// <returns>Reviewed six-definition immutable registry.</returns>
    public static ToolRegistry CreateWithCodex(int timeoutMilliseconds = 5000) =>
        new(CreateDefault(timeoutMilliseconds).Definitions.Concat(CodexDefinitions(timeoutMilliseconds)));

    internal static bool CodexName(string? name) => name is ToolNames.CodexStatus or ToolNames.ListWorkspaces
        or ToolNames.CodexReview or ToolNames.CodexTaskStatus;

    private static IReadOnlyList<ToolDefinition> CodexDefinitions(int timeout)
    {
        var device = new ToolArgumentSchema(1, 64, DevicePattern);
        return new[]
        {
            Definition(ToolNames.CodexStatus, "Observe sanitized Agent-local Codex installation/capability. Never authenticates or executes a review.",
                new Dictionary<string, ToolArgumentSchema> { ["targetDeviceId"] = device }),
            Definition(ToolNames.ListWorkspaces, "List only approved synthetic workspace identifiers/display names on the selected Agent, never filesystem paths.",
                new Dictionary<string, ToolArgumentSchema> { ["targetDeviceId"] = device }),
            Definition(ToolNames.CodexReview, "Create an immutable read-only review proposal. It awaits a separate explicit Owner API approval; this tool NEVER launches Codex.",
                new Dictionary<string, ToolArgumentSchema> { ["targetDeviceId"] = device, ["workspaceId"] = device,
                    ["instruction"] = new(1, 1024, @"^[\s\S]{1,1024}$") }),
            Definition(ToolNames.CodexTaskStatus, "Read actual owned Codex task metadata only. Never return source, instructions or review output.",
                new Dictionary<string, ToolArgumentSchema> { ["taskId"] = new(36, 36, @"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$") })
        };

        ToolDefinition Definition(string name, string description, Dictionary<string, ToolArgumentSchema> fields) =>
            new(name, description, new(fields, fields.Keys.ToArray()), ToolOutputContract.CodexMetadata, "Owner",
                name == ToolNames.CodexReview ? ToolRisk.ProposalOnly : ToolRisk.ReadOnly, timeout, ToolExecutionLocation.Cloud, true);
    }

    private bool BindCodex(string name, JsonElement arguments, out ToolArguments bound)
    {
        bound = new();
        var definition = Find(name)!;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in arguments.EnumerateObject())
        {
            if (!seen.Add(property.Name) || !definition.InputSchema.Properties.TryGetValue(property.Name, out var schema)
                || property.Value.ValueKind != JsonValueKind.String || property.Value.GetString() is not { } value
                || value.Length < schema.MinLength || value.Length > schema.MaxLength
                || !Regex.IsMatch(value, schema.Pattern, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) return false;
        }
        if (seen.Count != definition.InputSchema.Required.Count) return false;
        if (name == ToolNames.CodexTaskStatus)
        {
            if (!Guid.TryParseExact(arguments.GetProperty("taskId").GetString(), "D", out var id) || id == Guid.Empty) return false;
            bound = new() { CodexTaskId = id };
            return true;
        }
        var device = arguments.GetProperty("targetDeviceId").GetString()!;
        if (!ProtocolRules.IsDeviceId(device)) return false;
        if (name != ToolNames.CodexReview) { bound = new(device); return true; }
        var workspace = arguments.GetProperty("workspaceId").GetString()!;
        var instruction = arguments.GetProperty("instruction").GetString()!;
        if (!CodexRules.ValidRequest(new(device, workspace, instruction))) return false;
        bound = new(device) { WorkspaceId = workspace, ReviewInstruction = instruction };
        return true;
    }

    private static bool ValidDefinition(ToolDefinition? definition)
    {
        if (definition is null || !KnownName(definition.Name) || !definition.Allowlisted || definition.RequiredRole != "Owner"
            || definition.Risk != (definition.Name == ToolNames.CodexReview ? ToolRisk.ProposalOnly : ToolRisk.ReadOnly)
            || definition.TimeoutMilliseconds is < 100 or > 10000
            || string.IsNullOrWhiteSpace(definition.Description) || definition.Description.Length > 256 || definition.Description.Any(char.IsControl)
            || definition.InputSchema?.Properties is null || definition.InputSchema.Required is null) return false;
        if (CodexName(definition.Name))
        {
            var expected = CodexDefinitions(definition.TimeoutMilliseconds).Single(d => d.Name == definition.Name);
            return definition.Location == expected.Location && definition.OutputContract == expected.OutputContract
                && definition.InputSchema.Required.SequenceEqual(expected.InputSchema.Required)
                && definition.InputSchema.Properties.Count == expected.InputSchema.Properties.Count
                && expected.InputSchema.Properties.All(p => definition.InputSchema.Properties.TryGetValue(p.Key, out var schema) && schema == p.Value);
        }
        if (definition.Name == ToolNames.ListConnectedDevices)
            return definition.Location == ToolExecutionLocation.Cloud && definition.OutputContract == ToolOutputContract.ConnectedDevices
                && definition.InputSchema.Properties.Count == 0 && definition.InputSchema.Required.Count == 0;
        return definition.Location == ToolExecutionLocation.Agent && definition.OutputContract == ToolOutputContract.PingReceipt
            && definition.InputSchema.Properties.Count == 1 && definition.InputSchema.Required.SequenceEqual(["targetDeviceId"])
            && definition.InputSchema.Properties.TryGetValue("targetDeviceId", out var field)
            && field == new ToolArgumentSchema(1, 64, DevicePattern);
    }
}

/// <summary>Application authorization independent of Gemini instructions/arguments.</summary>
public interface IToolAuthorizationPolicy
{
    /// <summary>Checks trusted caller, allowlist, privilege and absolute deadline.</summary>
    /// <param name="context">Server-derived request context.</param>
    /// <param name="definition">Reviewed registration.</param>
    /// <returns>Whether declarations/execution are authorized.</returns>
    bool IsAuthorized(ToolExecutionContext context, ToolDefinition definition);
}

/// <summary>Local Owner-only/read-only/expiry policy; not model-defined permission.</summary>
public sealed class OwnerToolAuthorizationPolicy : IToolAuthorizationPolicy
{
    private readonly TimeProvider _clock;
    /// <summary>Captures UTC clock without I/O.</summary>
    /// <param name="clock">Optional deterministic test clock.</param>
    public OwnerToolAuthorizationPolicy(TimeProvider? clock = null) => _clock = clock ?? TimeProvider.System;
    /// <inheritdoc />
    public bool IsAuthorized(ToolExecutionContext context, ToolDefinition definition) => context is not null
        && context.IsAuthenticatedOwner && context.OwnerId is { Length: > 0 and <= 128 }
        && context.OwnerId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
        && context.ConversationId != Guid.Empty && context.OperationId != Guid.Empty && context.ExpiresAtUtc.Offset == TimeSpan.Zero
        && context.ExpiresAtUtc > _clock.GetUtcNow() && context.ExpiresAtUtc <= _clock.GetUtcNow().AddMinutes(2)
        && definition is { Allowlisted: true, RequiredRole: "Owner" } && ToolRegistry.KnownName(definition.Name)
        && definition.Risk == (definition.Name == ToolNames.CodexReview ? ToolRisk.ProposalOnly : ToolRisk.ReadOnly)
        && (!ToolRegistry.CodexName(definition.Name) || context.AllowCodexTools);
}

/// <summary>Cloud/Agent bridge consumes only authorized validated typed invocations.</summary>
public interface IToolExecutor
{
    /// <summary>Executes the exact definition once; no hidden retry or arbitrary-command capability.</summary>
    /// <param name="definition">Reviewed registration.</param>
    /// <param name="invocation">Typed validated invocation.</param>
    /// <param name="context">Trusted owner/deadline context.</param>
    /// <param name="cancellationToken">Whole-operation and tool deadline.</param>
    /// <returns>Typed actual result; never raw transport exceptions or free-form tool output.</returns>
    Task<ToolExecutionResult> ExecuteAsync(ToolDefinition definition, ToolInvocation invocation,
        ToolExecutionContext context, CancellationToken cancellationToken);
}

/// <summary>Bounded synchronous metadata-only audit; implementations must not perform unbounded I/O.</summary>
public interface IToolAuditSink
{
    /// <summary>Records authoritative metadata, never arguments, prompts, keys or signatures.</summary>
    /// <param name="context">Trusted owner/session mapping.</param>
    /// <param name="metadata">Safe execution state.</param>
    void Record(ToolExecutionContext context, ToolExecutionMetadata metadata);
    /// <summary>Returns only one owner's bounded operation evidence.</summary>
    /// <param name="ownerId">Authenticated owner identity.</param>
    /// <param name="operationId">Logical request ID.</param>
    /// <returns>Detached metadata snapshot.</returns>
    IReadOnlyList<ToolExecutionMetadata> Read(string ownerId, Guid operationId);
}

/// <summary>Process-local bounded audit; restart loses evidence, eviction is not durable retention.</summary>
public sealed class InMemoryToolAuditSink : IToolAuditSink
{
    private readonly object _gate = new();
    private readonly Queue<(string Owner, ToolExecutionMetadata Metadata)> _records = new();
    private readonly int _capacity;
    /// <summary>Creates a bounded metadata queue.</summary>
    /// <param name="capacity">1–4096 records.</param>
    public InMemoryToolAuditSink(int capacity = 4096)
    {
        if (capacity is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
    }
    /// <inheritdoc />
    public void Record(ToolExecutionContext context, ToolExecutionMetadata metadata)
    {
        if (metadata.OperationId != context.OperationId || metadata.InvocationId == Guid.Empty
            || metadata.ToolName is not null && !ToolRegistry.KnownName(metadata.ToolName)
            || metadata.TargetDeviceId is not null && !ProtocolRules.IsDeviceId(metadata.TargetDeviceId)
            || !Enum.IsDefined(metadata.Status) || !Enum.IsDefined(metadata.Code) || metadata.ElapsedMilliseconds < 0)
            throw new InvalidOperationException("Invalid tool audit record.");
        lock (_gate)
        {
            if (_records.Count == _capacity) _records.Dequeue();
            _records.Enqueue((context.OwnerId, metadata));
        }
    }
    /// <inheritdoc />
    public IReadOnlyList<ToolExecutionMetadata> Read(string ownerId, Guid operationId)
    {
        lock (_gate) return _records.Where(r => r.Owner == ownerId && r.Metadata.OperationId == operationId).Select(r => r.Metadata).ToArray();
    }
}
