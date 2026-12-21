namespace Lumos.Brain;

/// <summary>Builds a separate system instruction and structured bounded visible context; never collects PC data.</summary>
public sealed class PromptContextBuilder
{
    private readonly ConversationOptions _options;
    private readonly string _system;

    /// <summary>Validates and captures nonsecret immutable settings; no provider call.</summary>
    /// <param name="options">Context/resource limits.</param>
    /// <param name="personality">Configured identity/instructions.</param>
    /// <exception cref="InvalidOperationException">Invalid bounds or insufficient budget for the largest user turn.</exception>
    public PromptContextBuilder(ConversationOptions options, LumosPersonalityOptions personality)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(personality);
        options.Validate();
        personality.Validate();
        _options = options;
        _system = $"Your name is {personality.Name}. The owner's preferred display name is {personality.OwnerDisplayName}.\n{personality.SystemInstructions}";
        if (_system.Length + options.MaxMessageCharacters > options.MaxContextCharacters)
            throw new InvalidOperationException("Conversation context budget is too small.");
    }

    /// <summary>Retains newest complete turns within count/character budgets, then appends the pending user role.</summary>
    /// <param name="history">Store-validated immutable complete turns.</param>
    /// <param name="text">Validated pending user text.</param>
    /// <returns>Structured context with no concatenated role transcript, tools or thought metadata.</returns>
    public GenerationContext Build(IReadOnlyList<ConversationMessage> history, string text)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (string.IsNullOrWhiteSpace(text) || text.Length > _options.MaxMessageCharacters || text.Contains('\0'))
            throw new ArgumentException("Invalid conversation context input.");
        var retained = history.TakeLast(_options.MaxHistoryMessages)
            .Select(m => new GenerationMessage(m.Role, m.Content)).ToList();
        while (retained.Count > 0 && _system.Length + text.Length + retained.Sum(m => m.Text.Length) > _options.MaxContextCharacters)
            retained.RemoveRange(0, 2);
        retained.Add(new(ConversationRole.User, text));
        return new(_system, retained.AsReadOnly());
    }
}
