using System.Threading.Channels;
using Lumos.Brain;

namespace Lumos.Tests;

/// <summary>Synthetic live factory; connects instantly with no network or credentials.</summary>
internal sealed class SyntheticLiveClientFactory : IGeminiLiveClientFactory
{
    private readonly int _maxConcurrentSessions;

    internal SyntheticLiveClientFactory(int maxConcurrentSessions = 2)
    {
        _maxConcurrentSessions = maxConcurrentSessions;
    }

    /// <summary>Factory state to inject on the next CreateSessionAsync call.</summary>
    internal LiveSessionStatus NextStatus { get; set; } = LiveSessionStatus.Connected;

    public bool IsConfigured => true;
    public int MaxConcurrentSessions => _maxConcurrentSessions;

    public Task<(LiveSessionStatus Status, IGeminiLiveSession? Session)> CreateSessionAsync(
        LiveSessionOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (NextStatus != LiveSessionStatus.Connected)
            return Task.FromResult<(LiveSessionStatus, IGeminiLiveSession?)>((NextStatus, null));
        return Task.FromResult<(LiveSessionStatus, IGeminiLiveSession?)>(
            (LiveSessionStatus.Connected, new SyntheticLiveSession()));
    }
}

/// <summary>Channel-backed live session double; exposes EnqueueEvent for scripted server events.</summary>
internal sealed class SyntheticLiveSession : IGeminiLiveSession
{
    private readonly Channel<LiveServerEvent> _events = Channel.CreateUnbounded<LiveServerEvent>();

    internal List<ReadOnlyMemory<byte>> AudioChunksSent { get; } = [];
    internal int EndOfTurnCount { get; private set; }

    /// <summary>Pushes an event that ReceiveAsync will return on the next call.</summary>
    internal void EnqueueEvent(LiveServerEvent evt) => _events.Writer.TryWrite(evt);

    /// <summary>Signals the session closed from the server side; ReceiveAsync returns null.</summary>
    internal void CompleteSession() => _events.Writer.TryComplete();

    public Task SendAudioAsync(ReadOnlyMemory<byte> pcm16k, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        AudioChunksSent.Add(pcm16k);
        return Task.CompletedTask;
    }

    public Task SendEndOfTurnAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        EndOfTurnCount++;
        return Task.CompletedTask;
    }

    public async ValueTask<LiveServerEvent?> ReceiveAsync(CancellationToken cancellationToken)
    {
        try { return await _events.Reader.ReadAsync(cancellationToken); }
        catch (ChannelClosedException) { return null; }
    }

    public Task CloseAsync(CancellationToken cancellationToken)
    {
        _events.Writer.TryComplete();
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _events.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }
}
