using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Channels;
using Lumos.Agent;
using Lumos.Cloud;
using Lumos.Contracts;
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
    internal HttpClient Owner { get; private set; } = null!;

    internal static async Task<LocalTestHost> StartAsync(int port = 0, TimeProvider? clock = null, BrainRuntime? brain = null,
        CodexTaskOptions? codexOptions = null, BrowserCredentials? browserCredentials = null, int browserPort = 0)
    {
        var host = new LocalTestHost();
        var credentials = LocalCredentials.Create(OwnerToken, new Dictionary<string, string>
        {
            ["pc-one"] = DeviceToken, ["pc-two"] = OtherToken
        });
        // bindHttpsListener=false: test hosts never add an HTTPS listener (no dev-cert is required,
        // no port conflicts between parallel tests). Enforcement middleware still activates when browserPort > 0.
        host.App = CloudApplication.Build(credentials, port, clock, host.Logs, brain, codexOptions,
            browserCredentials: browserCredentials, browserPort: browserPort, bindHttpsListener: false);
        await host.App.StartAsync(host.Deadline.Token);
        host.InitAddress();
        return host;
    }

    internal void InitAddress()
    {
        Address = new Uri(App.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.Single());
        Owner = Client(OwnerToken);
    }

    internal HttpClient Client(string? token = null)
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(5) };
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    internal HttpClient AnonymousClient() => Client();

    internal HttpClient ClientWithCookie(string sessionCookieValue)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        var client = new HttpClient(handler) { BaseAddress = Address, Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.Add("Cookie", $"lumos-session={sessionCookieValue}");
        return client;
    }

    internal HttpClient BrowserClient(string sessionCookieValue, string antiforgeryToken)
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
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
