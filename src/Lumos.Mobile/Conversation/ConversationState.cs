using Lumos.Mobile.Auth;

namespace Lumos.Mobile.Conversation;

/// <summary>Honest conversation lifecycle phases; never claimed without server confirmation.</summary>
public enum ConversationPhase
{
    /// <summary>No request in flight; ready for input or showing last result.</summary>
    Idle,
    /// <summary>HTTP request submitted; waiting for Cloud response.</summary>
    Sending,
    /// <summary>Server returned an error or provider failure.</summary>
    Error
}

/// <summary>Scoped reactive conversation state. Never persists messages to storage.</summary>
public sealed class ConversationState(BrowserApiClient api)
{
    private int _revision;
    /// <summary>Active session ID, or null if no session has been created.</summary>
    public Guid? ConversationId { get; private set; }
    /// <summary>Bounded visible message history for the active session.</summary>
    public IReadOnlyList<BrowserConversationMessage> Messages { get; private set; } = [];
    /// <summary>Current lifecycle phase; Idle means ready for input.</summary>
    public ConversationPhase Phase { get; private set; } = ConversationPhase.Idle;
    /// <summary>Human-readable error from the last failed operation, or null if no error.</summary>
    public string? LastError { get; private set; }

    /// <summary>Signals that the state has changed. UI components subscribe and unsubscribe on disposal.</summary>
    public event Action? Changed;

    /// <summary>Loads an existing server conversation; clears local content when access fails.</summary>
    public async Task OpenAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var revision = _revision;
        var outcome = await api.OpenConversationAsync(id, cancellationToken);
        if (revision != _revision) return;
        ClearLocalState();
        if (outcome?.Session is {} session) { ConversationId = session.ConversationId; Messages = session.Messages; Changed?.Invoke(); }
    }

    /// <summary>Creates a fresh conversation session.</summary>
    public async Task CreateAsync(CancellationToken cancellationToken = default)
    {
        Phase = ConversationPhase.Sending;
        LastError = null;
        Changed?.Invoke();
        var revision = _revision;
        // Ensure the session (and antiforgery token) is initialized before the POST.
        // On page reload the in-memory token is lost; GetSessionAsync restores it from the cookie.
        if (!api.HasSession)
            await api.GetSessionAsync(cancellationToken);
        var outcome = await api.CreateConversationAsync(cancellationToken);
        if (revision != _revision) return;
        if (outcome?.Session is not null)
        {
            ConversationId = outcome.Session.ConversationId;
            Messages = outcome.Session.Messages;
            Phase = ConversationPhase.Idle;
        }
        else
        {
            Phase = ConversationPhase.Error;
            LastError = "Could not create a conversation session.";
        }
        Changed?.Invoke();
    }

    /// <summary>Sends a user message and waits for the assistant response.</summary>
    public async Task SendAsync(string text, bool enableTools = false, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        if ((await api.GetSessionAsync(cancellationToken))?.IsAuthenticated != true) { ClearLocalState(); LastError = "Session expired. Sign in again."; Phase = ConversationPhase.Error; Changed?.Invoke(); return; }
        if (ConversationId is null) await CreateAsync(cancellationToken);
        if (Phase == ConversationPhase.Error && ConversationId is null) return;

        Phase = ConversationPhase.Sending;
        LastError = null;
        Changed?.Invoke();
        try
        {
            var revision = _revision;
            var outcome = await api.SendMessageAsync(ConversationId!.Value, text, enableTools, cancellationToken: cancellationToken);
            if (revision != _revision) return;
            if (outcome?.Session is not null)
            {
                Messages = outcome.Session.Messages;
                Phase = ConversationPhase.Idle;
            }
            else
            {
                Phase = ConversationPhase.Error;
                LastError = StatusToMessage(outcome?.Status);
            }
        }
        catch (OperationCanceledException) { Phase = ConversationPhase.Idle; }
        catch { Phase = ConversationPhase.Error; LastError = "Connection error."; }
        Changed?.Invoke();
    }

    /// <summary>Resets to a new empty conversation.</summary>
    public async Task NewConversationAsync(CancellationToken cancellationToken = default)
    {
        ConversationId = null;
        Messages = [];
        Phase = ConversationPhase.Idle;
        LastError = null;
        Changed?.Invoke();
        await CreateAsync(cancellationToken);
    }

    /// <summary>Clears local state without calling the server (use on logout).</summary>
    public void ClearLocalState()
    {
        _revision++;
        ConversationId = null;
        Messages = [];
        Phase = ConversationPhase.Idle;
        LastError = null;
        Changed?.Invoke();
    }

    private static string StatusToMessage(BrowserConversationStatus? status) => status switch
    {
        BrowserConversationStatus.ProviderUnavailable => "AI provider is unavailable.",
        BrowserConversationStatus.ProviderFailed => "AI did not produce a response.",
        BrowserConversationStatus.DeadlineExceeded => "Request timed out.",
        BrowserConversationStatus.CapacityExceeded => "Session capacity reached.",
        BrowserConversationStatus.Forbidden => "Not authorized.",
        BrowserConversationStatus.Busy => "Service is busy. Try again.",
        _ => "An error occurred."
    };
}
