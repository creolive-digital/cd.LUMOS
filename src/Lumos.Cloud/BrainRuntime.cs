using System.Text.Json.Serialization;
using Lumos.Brain;

namespace Lumos.Cloud;

/// <summary>Safe optional-provider startup state; never carries paths, references or raw exceptions.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BrainConfigurationStatus>))]
internal enum BrainConfigurationStatus { Unconfigured, Configured, InvalidConfiguration }

/// <summary>Cloud-lifetime provider and conversation composition; no generation or secret lookup at startup.</summary>
internal sealed class BrainRuntime : IDisposable
{
    private IDisposable? _ownedTransport;
    private IDisposable? _ownedLiveClient;
    internal ProviderManager? Providers { get; }
    internal BrainConfigurationStatus ConfigurationStatus { get; }
    internal IConversationStore Store { get; }
    internal IConversationService Conversations { get; }
    internal ConversationConfiguration Configuration { get; }
    /// <summary>Optional Gemini Live factory; null when LUMOS_LIVE_CONFIG is absent or invalid.</summary>
    internal IGeminiLiveClientFactory? LiveClient { get; }

    internal BrainRuntime(ProviderManager? providers = null, ConversationConfiguration? configuration = null,
        TimeProvider? clock = null, BrainConfigurationStatus status = BrainConfigurationStatus.Unconfigured,
        IDisposable? ownedTransport = null, IGeminiLiveClientFactory? liveClient = null)
    {
        configuration ??= new();
        Configuration = configuration;
        Providers = providers;
        ConfigurationStatus = providers is null ? status : BrainConfigurationStatus.Configured;
        _ownedTransport = ownedTransport;
        LiveClient = liveClient;
        _ownedLiveClient = liveClient as IDisposable;
        Store = new InMemoryConversationStore(configuration.Conversation, clock);
        Conversations = new ConversationService(Store, providers, configuration.Conversation,
            new PromptContextBuilder(configuration.Conversation, configuration.Personality), clock);
    }

    internal static async Task<BrainRuntime> LoadAsync(string providerPath, string conversationPath,
        CancellationToken cancellationToken, string? livePath = null)
    {
        try
        {
            var conversation = await ConversationConfiguration.LoadAsync(conversationPath, cancellationToken);
            if (!File.Exists(providerPath)) return new(configuration: conversation);
            var configuration = await ProviderConfiguration.LoadAsync(providerPath, cancellationToken);
            var store = EnvironmentSecretStore.Create(allowWindowsUserScope: true);
            var transport = GeminiTransport.Create();
            IGeminiLiveClientFactory? liveClient = null;
            try
            {
                var providers = new ProviderManager(configuration, new ProviderCredentialResolver(configuration, store), transport);
                if (livePath is not null && File.Exists(livePath))
                {
                    try
                    {
                        var liveConfig = await LiveProviderConfiguration.LoadAsync(livePath, cancellationToken);
                        liveClient = new GeminiLiveClientFactory(liveConfig, store);
                    }
                    catch (Exception) { }
                }
                return new(providers, conversation, ownedTransport: transport, liveClient: liveClient);
            }
            catch { transport.Dispose(); (liveClient as IDisposable)?.Dispose(); throw; }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return new(status: BrainConfigurationStatus.InvalidConfiguration); }
    }

    /// <summary>Disposes owned transport and live client factory; injected test dependencies remain caller-owned.</summary>
    public void Dispose()
    {
        Interlocked.Exchange(ref _ownedTransport, null)?.Dispose();
        Interlocked.Exchange(ref _ownedLiveClient, null)?.Dispose();
    }
}
