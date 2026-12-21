using System.Text;
using System.Text.Json;
using Lumos.Contracts;

namespace Lumos.Brain;

/// <summary>Ephemeral provider-only turn. Raw parts/signatures have no public accessor or serialization surface.</summary>
internal sealed class ProviderFunctionTurn
{
    private readonly JsonElement _parts;
    internal string Name { get; }
    internal string? CallId { get; }
    internal JsonElement Arguments { get; }
    internal int ByteCount { get; }

    private ProviderFunctionTurn(JsonElement parts, string name, string? id, JsonElement arguments, int bytes)
    { _parts = parts.Clone(); Name = name; CallId = id; Arguments = arguments.Clone(); ByteCount = bytes; }

    internal static (GenerationStatus Status, ProviderFunctionTurn? Turn) Parse(JsonElement content)
    {
        if (content.ValueKind != JsonValueKind.Object
            || content.TryGetProperty("role", out var role) && (role.ValueKind != JsonValueKind.String || role.GetString() != "model")
            || !content.TryGetProperty("parts", out var parts) || parts.ValueKind != JsonValueKind.Array || parts.GetArrayLength() is 0 or > 32)
            return (GenerationStatus.InvalidFunctionCall, null);
        var bytes = Encoding.UTF8.GetByteCount(parts.GetRawText());
        if (bytes > 65536) return (GenerationStatus.InvalidFunctionCall, null);
        var calls = new List<JsonElement>();
        foreach (var part in parts.EnumerateArray())
        {
            if (part.ValueKind != JsonValueKind.Object) return (GenerationStatus.InvalidFunctionCall, null);
            var fields = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in part.EnumerateObject())
                if (!fields.Add(property.Name) || property.Name is not ("text" or "thought" or "thoughtSignature" or "functionCall"))
                    return (GenerationStatus.InvalidFunctionCall, null);
            if (part.TryGetProperty("text", out var text) && text.ValueKind != JsonValueKind.String
                || part.TryGetProperty("thought", out var thought) && thought.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
                || part.TryGetProperty("thoughtSignature", out var signature)
                    && (signature.ValueKind != JsonValueKind.String || signature.GetString()!.Length > 16384))
                return (GenerationStatus.InvalidFunctionCall, null);
            if (part.TryGetProperty("functionCall", out var call))
            {
                if (part.TryGetProperty("text", out _) || part.TryGetProperty("thought", out thought) && thought.ValueKind == JsonValueKind.True)
                    return (GenerationStatus.InvalidFunctionCall, null);
                calls.Add(call);
            }
        }
        if (calls.Count > 1) return (GenerationStatus.ParallelFunctionCalls, null);
        if (calls.Count != 1 || calls[0].ValueKind != JsonValueKind.Object) return (GenerationStatus.InvalidFunctionCall, null);
        var function = calls[0];
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in function.EnumerateObject())
            if (!names.Add(property.Name) || property.Name is not ("name" or "args" or "id")) return (GenerationStatus.InvalidFunctionCall, null);
        if (!function.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
            || name.GetString() is not { Length: > 0 and <= 128 } functionName
            || !functionName.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')) return (GenerationStatus.InvalidFunctionCall, null);
        string? id = null;
        if (function.TryGetProperty("id", out var idValue))
        {
            if (idValue.ValueKind != JsonValueKind.String || idValue.GetString() is not { Length: > 0 and <= 256 } value)
                return (GenerationStatus.InvalidFunctionCall, null);
            id = value;
        }
        using var empty = JsonDocument.Parse("{}");
        var arguments = function.TryGetProperty("args", out var args) ? args : empty.RootElement;
        if (arguments.ValueKind != JsonValueKind.Object || arguments.GetRawText().Length > (functionName == ToolNames.CodexReview ? 8192 : 4096))
            return (GenerationStatus.InvalidFunctionCall, null);
        return (GenerationStatus.FunctionCallRequested, new(parts, functionName, id, arguments, bytes));
    }

    internal object ModelContent() => new { role = "model", parts = _parts };
    internal object FunctionContent(ToolExecutionResult result)
    {
        var response = new Dictionary<string, object?>
        {
            ["name"] = Name,
            ["response"] = new
            {
                status = result.Metadata.Status.ToString(), code = result.Metadata.Code.ToString(),
                invocationId = result.Metadata.InvocationId, taskId = result.Metadata.TaskId,
                targetDeviceId = result.Metadata.TargetDeviceId, devices = result.Devices, ping = result.Ping, codex = result.Codex
            }
        };
        if (CallId is not null) response["id"] = CallId;
        return new { role = "user", parts = new[] { new { functionResponse = response } } };
    }
    public override string ToString() => "[INTERNAL PROVIDER TURN]";
}

/// <summary>Bounded immutable continuation, inaccessible to HTTP input/output.</summary>
internal sealed record FunctionRequestContext(IReadOnlyList<ToolDefinition> Declarations,
    IReadOnlyList<(ProviderFunctionTurn Turn, ToolExecutionResult Result)> Exchanges, string? PinnedProviderId = null)
{
    internal bool IsValid => Declarations.Count is > 0 and <= 6
        && Declarations.All(d => d is { Allowlisted: true } && ToolRegistry.KnownName(d.Name))
        && Exchanges.Count <= 3 && Exchanges.Sum(e => e.Turn.ByteCount + JsonSerializer.SerializeToUtf8Bytes(e.Result).Length) <= 65536;
    internal void Apply(Dictionary<string, object> payload, IEnumerable<object> initial)
    {
        var contents = initial.ToList();
        foreach (var (turn, result) in Exchanges) { contents.Add(turn.ModelContent()); contents.Add(turn.FunctionContent(result)); }
        payload["contents"] = contents;
        payload["tools"] = new[] { new { functionDeclarations = Declarations.Select(d => new
            { name = d.Name, description = d.Description, parametersJsonSchema = d.InputSchema }).ToArray() } };
        payload["toolConfig"] = new { functionCallingConfig = new { mode = "AUTO" } };
    }
    public override string ToString() => "[INTERNAL FUNCTION CONTEXT]";
}
