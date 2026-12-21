using Microsoft.JSInterop;

namespace Lumos.Mobile.Preferences;

/// <summary>Browser read result containing only nonsecret preference text and storage availability.</summary>
/// <param name="Value">Untrusted JSON or null.</param>
/// <param name="Available">Whether browser storage was accessible.</param>
public sealed record StorageSnapshot(string? Value, bool Available);

/// <summary>Scoped UI preference state; serializes updates and tolerates denied/quota-limited browser storage.</summary>
/// <param name="javascript">Browser interop, restricted to the two preference functions.</param>
public sealed class PreferenceStore(IJSRuntime javascript)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Current validated appearance values; never an authentication state.</summary>
    public UiPreferences Current { get; private set; } = UiPreferences.Default;
    /// <summary>True after the first initialization attempt.</summary>
    public bool IsReady { get; private set; }
    /// <summary>False when preferences can only be retained in this tab's memory.</summary>
    public bool StorageAvailable { get; private set; } = true;
    /// <summary>Signals a completed load or update. UI subscribers must unsubscribe on disposal.</summary>
    public event Action? Changed;

    /// <summary>Loads at most once; invalid content uses defaults, interop failure uses memory only.</summary>
    /// <param name="cancellationToken">Cancels gate waiting or JS I/O; cancellation propagates.</param>
    /// <returns>Completion after validated state is installed.</returns>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (IsReady) return;
            try
            {
                var snapshot = await javascript.InvokeAsync<StorageSnapshot>("lumosPreferences.read", cancellationToken);
                Current = PreferenceCodec.Decode(snapshot?.Value);
                StorageAvailable = snapshot?.Available == true;
            }
            catch (JSException) { StorageAvailable = false; }
            catch (InvalidOperationException) { StorageAvailable = false; }
            IsReady = true;
        }
        finally { _gate.Release(); }
        Changed?.Invoke();
    }

    /// <summary>Applies validated preferences and attempts persistence; storage errors keep in-memory changes.</summary>
    /// <param name="value">Exactly the three nonsecret appearance values.</param>
    /// <param name="cancellationToken">Cancels gate waiting or interop; cancellation propagates.</param>
    /// <returns>Completion after update and notification.</returns>
    /// <exception cref="ArgumentException">Invalid preferences, before any state change.</exception>
    public async Task UpdateAsync(UiPreferences value, CancellationToken cancellationToken = default)
    {
        var encoded = PreferenceCodec.Encode(value);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            try { StorageAvailable = await javascript.InvokeAsync<bool>("lumosPreferences.write", cancellationToken, encoded); }
            catch (JSException) { StorageAvailable = false; }
            catch (InvalidOperationException) { StorageAvailable = false; }
            Current = value;
            IsReady = true;
        }
        finally { _gate.Release(); }
        Changed?.Invoke();
    }
}
