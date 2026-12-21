namespace Lumos.Brain;

/// <summary>One text-only structured provider message, without thought signatures or tools.</summary>
/// <param name="Role">User or assistant, mapped to user/model in REST.</param>
/// <param name="Text">Bounded untrusted visible text.</param>
public sealed record GenerationMessage(ConversationRole Role, string Text)
{
    /// <summary>Omits message text.</summary>
    public override string ToString() => $"GenerationMessage: {Role}";
}

/// <summary>Separate trusted system instructions and alternating visible message context.</summary>
/// <param name="SystemInstruction">Owner-configured bounded instruction text.</param>
/// <param name="Messages">Odd number of alternating user/assistant messages, ending with the new user turn.</param>
public sealed record GenerationContext(string SystemInstruction, IReadOnlyList<GenerationMessage> Messages)
{
    /// <summary>Omits both instructions and conversation content.</summary>
    public override string ToString() => "GenerationContext [REDACTED]";
}

/// <summary>Shared one-shot/structured validation and defensive snapshot before asynchronous work.</summary>
internal static class GenerationRequestRules
{
    internal static bool TrySnapshot(GenerationRequest? request, out GenerationRequest snapshot)
    {
        snapshot = null!;
        if (request is null || string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Length > 8192
            || request.MaxOutputTokens is < 1 or > 1024 || request.Functions is { IsValid: false }
            || request.Functions is not null && request.Context is null) return false;
        if (request.Context is null) { snapshot = request; return true; }
        var context = request.Context;
        if (string.IsNullOrWhiteSpace(context.SystemInstruction) || context.SystemInstruction.Length > 8192
            || context.Messages is not { Count: > 0 and <= 41 } || context.Messages.Count % 2 != 1) return false;
        var messages = context.Messages.ToArray();
        var total = context.SystemInstruction.Length;
        for (var i = 0; i < messages.Length; i++)
        {
            var message = messages[i];
            if (message is null || message.Role != (i % 2 == 0 ? ConversationRole.User : ConversationRole.Assistant)
                || string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 8192) return false;
            total += message.Text.Length;
        }
        if (total > 32768 || messages[^1].Text != request.Prompt) return false;
        snapshot = request with { Context = context with { Messages = Array.AsReadOnly(messages) } };
        return true;
    }
}
