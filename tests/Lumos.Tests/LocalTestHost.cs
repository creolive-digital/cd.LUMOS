using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Net.Sockets;
using System.Net.Http.Json;
using System.Threading.Channels;
using Lumos.Agent;
using Lumos.Brain;
using Lumos.Cloud;
using Lumos.Contracts;
using Lumos.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TaskStatus = Lumos.Contracts.TaskStatus;

namespace Lumos.Tests;

/// <summary>Real Kestrel socket fixture with intentionally synthetic, test-only credentials.</summary>
internal sealed class LocalTestHost : IAsyncDisposable
{
    internal static string OwnerToken => Convert.ToBase64String(Enumerable.Repeat((byte)1, 32).ToArray());
    internal static string DeviceToken => Convert.ToBase64String(Enumerable.Repeat((byte)2, 32).ToArray());
    internal static string OtherToken => Convert.ToBase64String(Enumerable.Repeat((byte)3, 32).ToArray());
    internal readonly CancellationTokenSource Deadline = new(TimeSpan.FromSeconds(30));
    internal readonly TestLogs Logs = new();
    internal WebApplication App { get; private set; } = null!;
    internal Uri Address { get; private set; } = null!;
    private bool _tls;
    internal static readonly X509Certificate2 Certificate = CreateCertificate();
    private static X509Certificate2 CreateCertificate()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder(); san.AddDnsName("localhost"); san.AddIpAddress(System.Net.IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }
    internal static HttpClientHandler Handler(bool cookies = false) => new()
    {
        AllowAutoRedirect = false, UseCookies = cookies,
        ServerCertificateCustomValidationCallback = (_, cert, _, errors) =>
        {
            if (cert is null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0) return false;
            using var chain = new X509Chain();
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.CustomTrustStore.Add(Certificate);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            return chain.Build(cert);
        }
    };
    internal HttpClient Owner { get; private set; } = null!;

    internal static async Task<LocalTestHost> StartAsync(int port = 0, TimeProvider? clock = null, BrainRuntime? brain = null,
        CodexTaskOptions? codexOptions = null, BrowserCredentials? browserCredentials = null, int browserPort = 0, string? mobileWwwRoot = null, bool enableBrowserTls = true,
        IGeminiLiveClientFactory? liveClient = null, PersistenceConfiguration? persistenceConfig = null, MemoryConfiguration? memoryConfig = null)
    {
        var host = new LocalTestHost();
        var credentials = LocalCredentials.Create(OwnerToken, new Dictionary<string, string>
        {
            ["pc-one"] = DeviceToken, ["pc-two"] = OtherToken
        });
        if (enableBrowserTls && browserCredentials is not null && browserPort == 0)
        {
            var reservation = new TcpListener(System.Net.IPAddress.Loopback, 0); reservation.Start();
            browserPort = ((System.Net.IPEndPoint)reservation.LocalEndpoint).Port; reservation.Stop(); host._tls = true;
        }
        // bindHttpsListener=false: test hosts never add an HTTPS listener (no dev-cert is required,
        // no port conflicts between parallel tests). Enforcement middleware still activates when browserPort > 0.
        host.App = CloudApplication.Build(credentials, port, clock, host.Logs, brain, codexOptions,
            browserCredentials: browserCredentials, browserPort: browserPort, mobileWwwRoot: mobileWwwRoot, bindHttpsListener: host._tls, browserCertificate: host._tls ? Certificate : null,
            liveClient: liveClient, persistenceConfig: persistenceConfig, memoryConfig: memoryConfig);
        if (persistenceConfig is not null)
            await CloudApplication.InitializePersistenceAsync(host.App, persistenceConfig, CancellationToken.None);
        await host.App.StartAsync(host.Deadline.Token);
        host.InitAddress();
        return host;
    }

    /// <summary>Creates a SQLite persistence config using a temp file database (isolated per test).</summary>
    internal static (PersistenceConfiguration, string) CreateTempSqliteConfig()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"lumos-test-{Guid.NewGuid():N}.db");
        var config = new PersistenceConfiguration { Provider = "sqlite", ConnectionString = $"Data Source={dbPath}" };
        return (config, dbPath);
    }

    internal void InitAddress()
    {
        Address = new Uri(App.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single(a => a.StartsWith(_tls ? "https:" : "http:", StringComparison.Ordinal)));
        Owner = Client(OwnerToken);
    }

    internal HttpClient Client(string? token = null)
    {
        var client = new HttpClient(Handler())
        { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(5) };
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    internal HttpClient AnonymousClient() => Client();

    internal HttpClient ClientWithCookie(string sessionCookieValue)
    {
        var handler = Handler();
        var client = new HttpClient(handler) { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.Add("Cookie", $"lumos-session={sessionCookieValue}");
        return client;
    }

    internal HttpClient BrowserClient(string sessionCookieValue, string antiforgeryToken)
    {
        var handler = Handler();
        var client = new HttpClient(handler) { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.Add("Cookie", $"lumos-session={sessionCookieValue}");
        client.DefaultRequestHeaders.Add("X-XSRF-Token", antiforgeryToken);
        return client;
    }

    internal HubConnection Connection(string? token)
    {
        return new HubConnectionBuilder().WithUrl(new Uri(Address, "/agentHub"), options =>
        {
            options.Transports = HttpTransportType.WebSockets;
            if (token is not null) options.Headers["Authorization"] = "Bearer " + token;
        }).Build();
    }

    internal async Task<HubConnection> ConnectAsync(string? token = null)
    {
        var connection = Connection(token ?? DeviceToken);
        await connection.StartAsync(Deadline.Token);
        await connection.InvokeAsync<AgentConnectionInfo>("GetConnectionInfo", Deadline.Token);
        return connection;
    }

    internal TaskRequest Request() => new(Guid.NewGuid(), Protocol.Version, "pc-one", Protocol.Ping,
        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(1));

    internal async Task<TaskSnapshot> WaitForResultAsync(Guid taskId)
    {
        while (true)
        {
            var task = await Owner.GetFromJsonAsync<TaskSnapshot>($"/api/tasks/{taskId}", Deadline.Token);
            Assert.NotNull(task);
            if (task.Status is TaskStatus.Succeeded or TaskStatus.Failed or TaskStatus.Expired) return task;
            await Task.Delay(10, Deadline.Token);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Owner.Dispose();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await App.StopAsync(stop.Token);
        await App.DisposeAsync();
        Deadline.Dispose();
    }
}

/// <summary>Real agent lifecycle wrapper; channel synchronization replaces arbitrary connection sleeps.</summary>
internal sealed class RunningAgent : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<AgentConnectionInfo> _registrations = Channel.CreateUnbounded<AgentConnectionInfo>();
    private readonly ILoggerFactory _logging;
    internal AgentRuntime Runtime { get; }
    internal Task Completion { get; }

    internal RunningAgent(Uri address, TestLogs logs, ICodexRuntime? codex = null)
    {
        _logging = LoggerFactory.Create(builder => builder.AddProvider(logs));
        Runtime = new AgentRuntime(new AgentSettings(address, "pc-one", LocalTestHost.DeviceToken), _logging.CreateLogger<AgentRuntime>(), codex: codex);
        Runtime.Registered += info => _registrations.Writer.TryWrite(info);
        Completion = Runtime.RunAsync(_stop.Token);
    }

    internal async Task<AgentConnectionInfo> RegisteredAsync() =>
        await _registrations.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        await Completion.WaitAsync(TimeSpan.FromSeconds(10));
        _stop.Dispose();
        _logging.Dispose();
    }
}

/// <summary>Thread-safe sanitized log capture for disclosure assertions.</summary>
internal sealed class TestLogs : ILoggerProvider, ILogger
{
    internal ConcurrentQueue<string> Messages { get; } = new();
    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => this;
    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => true;
    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Messages.Enqueue(formatter(state, exception));
    /// <inheritdoc />
    public void Dispose() { }
}

/// <summary>Deterministic wall clock for expiry tests; does not change the machine clock.</summary>
internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
    internal DateTimeOffset Now { get; set; } = now;
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now;
}
