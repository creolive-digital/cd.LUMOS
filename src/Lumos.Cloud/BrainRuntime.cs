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
    internal ProviderManager? Providers { get; }
    internal BrainConfigurationStatus ConfigurationStatus { get; }
    internal IConversationStore Store { get; }
    internal IConversationService Conversations { get; }
    internal ConversationConfiguration Configuration { get; }

    internal BrainRuntime(ProviderManager? providers = null, ConversationConfiguration? configuration = null,
        TimeProvider? clock = null, BrainConfigurationStatus status = BrainConfigurationStatus.Unconfigured, IDisposable? ownedTransport = null)
    {
        configuration ??= new();
        Configuration = configuration;
        Providers = providers;
        ConfigurationStatus = providers is null ? status : BrainConfigurationStatus.Configured;
        _ownedTransport = ownedTransport;
        Store = new InMemoryConversationStore(configuration.Conversation, clock);
        Conversations = new ConversationService(Store, providers, configuration.Conversation,
            new PromptContextBuilder(configuration.Conversation, configuration.Personality), clock);
    }

    internal static async Task<BrainRuntime> LoadAsync(string providerPath, string conversationPath, CancellationToken cancellationToken)
    {
        try
        {
            var conversation = await ConversationConfiguration.LoadAsync(conversationPath, cancellationToken);
            if (!File.Exists(providerPath)) return new(configuration: conversation);
            var configuration = await ProviderConfiguration.LoadAsync(providerPath, cancellationToken);
            var store = EnvironmentSecretStore.Create(allowWindowsUserScope: true);
            var transport = GeminiTransport.Create();
            try
            {
                var providers = new ProviderManager(configuration, new ProviderCredentialResolver(configuration, store), transport);
                return new(providers, conversation, ownedTransport: transport);
            }
            catch { transport.Dispose(); throw; }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return new(status: BrainConfigurationStatus.InvalidConfiguration); }
    }

    /// <summary>Disposes only the owned real adapter; injected test dependencies remain caller-owned.</summary>
    public void Dispose() => Interlocked.Exchange(ref _ownedTransport, null)?.Dispose();
}
