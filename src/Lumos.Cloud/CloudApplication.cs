using System.Net;
using System.Security.Cryptography.X509Certificates;
using Lumos.Contracts;
using Lumos.Brain;
using Lumos.Persistence;
using Lumos.Persistence.Search;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;

namespace Lumos.Cloud;

/// <summary>Builds the isolated loopback host; also used by real-socket integration tests.</summary>
internal static class CloudApplication
{
    internal static WebApplication Build(LocalCredentials credentials, int port = 5140,
        TimeProvider? clock = null, ILoggerProvider? logProvider = null, BrainRuntime? brain = null,
        CodexTaskOptions? codexOptions = null, BrowserCredentials? browserCredentials = null,
        int browserPort = 0, string? mobileWwwRoot = null, bool bindHttpsListener = true,
        X509Certificate2? browserCertificate = null, IGeminiLiveClientFactory? liveClient = null,
        PersistenceConfiguration? persistenceConfig = null, MemoryConfiguration? memoryConfig = null,
        EmbeddingConfiguration? embeddingConfig = null)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (port is < 0 or > 65535) throw new InvalidOperationException("Invalid local port.");
        if (browserPort is < 0 or > 65535) throw new InvalidOperationException("Invalid browser port.");
        // bindHttpsListener=false is used in test hosts: enforcement middleware remains active but no TLS listener is added.
        var devCert = (browserPort > 0 && bindHttpsListener) ? (browserCertificate ?? FindDevCertificate()) : null;
        if (browserPort > 0 && bindHttpsListener && devCert is null)
            throw new InvalidOperationException("Browser HTTPS certificate unavailable.");
        // Empty bootstrap avoids enumerating ambient environment credentials, including in normal tests.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            Args = [], EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory
        });
        // Ignore ambient Kestrel/URL/command-line settings: they must not add public listeners.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection();
        builder.WebHost.UseSetting(WebHostDefaults.ServerUrlsKey, "");
        builder.WebHost.UseSetting(WebHostDefaults.HttpPortsKey, "");
        builder.WebHost.UseSetting(WebHostDefaults.HttpsPortsKey, "");
        builder.Host.UseConsoleLifetime();
        builder.Services.AddRouting();
        builder.WebHost.UseKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, port);
            if (browserPort > 0 && devCert is not null)
                options.Listen(IPAddress.Loopback, browserPort, lo => lo.UseHttps(devCert));
            options.Limits.MaxRequestBodySize = 8192;
        });
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole();
        // Framework diagnostics can contain remote method names/URLs; keep only allowlisted application logs.
        builder.Logging.AddFilter("Microsoft", LogLevel.None);
        if (logProvider is not null) builder.Logging.AddProvider(logProvider);
        builder.Services.AddSingleton(credentials);
        builder.Services.AddSingleton(clock ?? TimeProvider.System);
        builder.Services.AddSingleton<TaskCoordinator>();
        builder.Services.AddSingleton<CapabilityCoordinator>();
        codexOptions ??= new();
        codexOptions.Validate();
        builder.Services.AddSingleton(codexOptions);
        builder.Services.AddSingleton<CodexTaskCoordinator>();
        var runtime = brain ?? new BrainRuntime(clock: clock);
        builder.Services.AddSingleton(_ => runtime);
        builder.Services.AddSingleton(runtime.Store);
        builder.Services.AddSingleton(runtime.Conversations);
        builder.Services.AddSingleton(runtime.Configuration.Tools);
        builder.Services.AddSingleton<IToolRegistry>(ToolRegistry.CreateWithCodex(runtime.Configuration.Tools.ToolTimeoutMilliseconds));
        builder.Services.AddSingleton<IToolAuthorizationPolicy, OwnerToolAuthorizationPolicy>();
        builder.Services.AddSingleton<IToolAuditSink, InMemoryToolAuditSink>();
        builder.Services.AddSingleton<IToolExecutor, CloudToolExecutor>();
        builder.Services.AddSingleton<ToolExecutionCoordinator>();
        builder.Services.AddSingleton(sp => new FunctionCallOrchestrator(runtime.Providers,
            sp.GetRequiredService<IToolRegistry>(), sp.GetRequiredService<IToolAuthorizationPolicy>(),
            sp.GetRequiredService<ToolExecutionCoordinator>(), runtime.Configuration.Tools, clock));
        if (runtime.Providers is { } providers) builder.Services.AddSingleton(providers);
        // BrowserGatewayOptions is always registered; HasBrowserPort = false when browserPort = 0.
        builder.Services.AddSingleton(new BrowserGatewayOptions(browserPort));
        // Live voice services (optional; registered only when LUMOS_LIVE_CONFIG is loaded successfully).
        if (liveClient is not null)
        {
            builder.Services.AddSingleton<IGeminiLiveClientFactory>(liveClient);
            builder.Services.AddSingleton(new VoiceSessionCoordinator(liveClient.MaxConcurrentSessions));
        }
        // Browser authentication services (optional; null browserCredentials disables browser auth).
        if (browserCredentials is not null)
        {
            builder.Services.AddSingleton(browserCredentials);
            builder.Services.AddSingleton<BrowserSessionStore>();
            builder.Services.AddSingleton<BrowserLoginLimiter>();
            builder.Services.AddSingleton<BrowserPreAuthStore>();
        }
        // Persistence and memory services (optional; absent when LUMOS_DB_CONFIG not set).
        if (persistenceConfig is not null)
        {
            builder.Services.AddLumosPersistence(persistenceConfig);
            builder.Services.AddSingleton(persistenceConfig);
            var mc = memoryConfig ?? new MemoryConfiguration();
            var ec = embeddingConfig ?? new EmbeddingConfiguration();
            builder.Services.AddSingleton(mc);
            builder.Services.AddSingleton(ec);
            builder.Services.AddSingleton<IEmbeddingProvider, SyntheticEmbeddingProvider>();
            builder.Services.AddScoped<MemoryRetrievalService>();
            if (persistenceConfig.Provider == "sqlserver")
                builder.Services.AddScoped<IVectorSearchProvider, SqlServerVectorSearchProvider>();
            builder.Services.AddSingleton<ActionApprovalCoordinator>();
            builder.Services.AddHostedService<SchedulerService>();
        }
        var authBuilder = builder.Services.AddAuthentication("Local")
            .AddScheme<AuthenticationSchemeOptions, LocalAuthenticationHandler>("Local", _ => { });
        if (browserCredentials is not null)
            authBuilder.AddScheme<AuthenticationSchemeOptions, BrowserAuthenticationHandler>(
                BrowserAuthenticationHandler.SchemeName, _ => { });
        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("Owner", policy => policy.RequireAuthenticatedUser().RequireRole("Owner"));
            options.AddPolicy("Device", policy => policy.RequireAuthenticatedUser().RequireRole("Device"));
            if (browserCredentials is not null)
                options.AddPolicy("BrowserOwner", policy =>
                    policy.AddAuthenticationSchemes(BrowserAuthenticationHandler.SchemeName)
                          .RequireAuthenticatedUser().RequireRole("BrowserOwner"));
        });
        builder.Services.AddSignalR(options =>
        {
            options.EnableDetailedErrors = false;
            options.MaximumReceiveMessageSize = 8192;
            options.HandshakeTimeout = TimeSpan.FromSeconds(5);
        });
        var app = builder.Build();
        ((ConversationService)runtime.Conversations).ConfigureTools(app.Services.GetRequiredService<FunctionCallOrchestrator>());
        // Wire memory context factory into ConversationService (singleton safe via scope factory).
        if (persistenceConfig is not null)
        {
            var scopeFactory = app.Services.GetRequiredService<IServiceScopeFactory>();
            ((ConversationService)runtime.Conversations).ConfigureMemory(async (query, ct) =>
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var svc = scope.ServiceProvider.GetRequiredService<MemoryRetrievalService>();
                return await svc.BuildMemoryContextAsync(query, false, true, ct);
            });
        }
        app.Use(async (context, next) =>
        {
            // Text JSON may expand Sinhala characters; task/hub limits remain unchanged.
            if ((context.Request.Path.StartsWithSegments("/api/conversations") ||
                 context.Request.Path.StartsWithSegments("/api/browser/conversations"))
                && context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
                bodyLimit.MaxRequestBodySize = 65536;
            if (context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote))
            {
                context.Response.StatusCode = 403;
                return;
            }
            // The .NET client sends headers. Query-string bearer credentials are never accepted.
            if (context.Request.Query.ContainsKey("access_token"))
            {
                context.Response.StatusCode = 400;
                return;
            }
            await next(context);
        });
        // HTTPS-only browser surface: block /api/browser/* and WASM static paths on the HTTP port.
        // Disabled gateway denies the same surface; configured gateway requires TLS on its dedicated port.
        {
            var localBrowserPort = browserPort;
            app.Use(async (context, next) =>
            {
                var isBrowserSurface = context.Request.Path.StartsWithSegments("/api/browser") ||
                    (!context.Request.Path.StartsWithSegments("/api") &&
                     !context.Request.Path.StartsWithSegments("/agentHub"));
                if (context.Request.Path.StartsWithSegments("/api/browser"))
                {
                    context.Response.Headers.CacheControl = "no-store";
                    context.Response.Headers.Pragma = "no-cache";
                }
                if (isBrowserSurface && (browserPort == 0 || !context.Request.IsHttps || context.Connection.LocalPort != localBrowserPort))
                {
                    context.Response.StatusCode = 403;
                    return;
                }
                await next(context);
            });
        }
        // Static WASM files must be served before auth/routing (pure static, no auth required).
        // When browserPort > 0, the HTTPS enforcement middleware above gates access to HTTPS port only.
        if (mobileWwwRoot is not null && Directory.Exists(mobileWwwRoot))
        {
            var provider = new PhysicalFileProvider(mobileWwwRoot);
            app.UseStaticFiles(new StaticFileOptions { FileProvider = provider });
        }
        app.UseWebSockets();
        app.UseAuthentication();
        app.UseAuthorization();
        CodexEndpoints.Map(app);
        app.MapGet("/api/agents", (TaskCoordinator tasks) => Results.Ok(tasks.Agents())).RequireAuthorization("Owner");
        app.MapPost("/api/tasks", SubmitAsync).RequireAuthorization("Owner");
        app.MapGet("/api/tasks/{taskId:guid}", (Guid taskId, TaskCoordinator tasks) =>
            tasks.Get(taskId) is { } task ? Results.Ok(task) : Error(ProtocolErrorCode.UnknownTask)).RequireAuthorization("Owner");
        app.MapHub<AgentHub>("/agentHub");
        ConversationEndpoints.Map(app);
        if (browserCredentials is not null)
        {
            BrowserEndpoints.Map(app);
            BrowserConversationEndpoints.Map(app);
            BrowserVoiceEndpoints.Map(app);
            BrowserDeviceEndpoints.Map(app);
            if (persistenceConfig is not null)
            {
                BrowserProfileEndpoints.Map(app);
                BrowserMemoryEndpoints.Map(app);
                BrowserPersistentConversationEndpoints.Map(app);
                BrowserCapabilityEndpoints.Map(app);
                BrowserSchedulerEndpoints.Map(app);
                BrowserWorkflowEndpoints.Map(app);
                BrowserApprovalEndpoints.Map(app);
            }
        }
        // SPA fallback: unknown routes return index.html for client-side routing (only when WASM is served).
        if (mobileWwwRoot is not null && Directory.Exists(mobileWwwRoot))
        {
            var indexPath = Path.Combine(mobileWwwRoot, "index.html");
            if (File.Exists(indexPath))
                app.MapFallback(() => Results.File(indexPath, "text/html"));
        }
        return app;
    }

    /// <summary>Initializes the database if persistence is configured. Call after Build() and before RunAsync().</summary>
    internal static async Task InitializePersistenceAsync(WebApplication app, PersistenceConfiguration config, CancellationToken cancellationToken)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<LumosDbContext>();
        await PersistenceServiceExtensions.InitializeDatabaseAsync(context, config.Provider, cancellationToken);
    }

    /// <summary>Finds the trusted localhost dev certificate from the CurrentUser cert store.</summary>
    private static X509Certificate2? FindDevCertificate()
    {
        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            var now = DateTime.UtcNow;
            return store.Certificates
                .Find(X509FindType.FindByIssuerName, "localhost", true)
                .Cast<X509Certificate2>()
                .Where(c => c.NotAfter > now
                    && c.Subject.Contains("localhost", StringComparison.OrdinalIgnoreCase)
                    && c.HasPrivateKey)
                .OrderByDescending(c => c.NotAfter)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    private static async Task<IResult> SubmitAsync(TaskRequest request, TaskCoordinator tasks, CancellationToken cancellationToken)
    {
        var (code, snapshot) = await tasks.SubmitAsync(request, cancellationToken);
        return code == ProtocolErrorCode.None
            ? Results.Accepted($"/api/tasks/{request.TaskId}", snapshot)
            : Error(code);
    }

    private static IResult Error(ProtocolErrorCode code) => Results.Json(new ProtocolError(code), statusCode: code switch
    {
        ProtocolErrorCode.UnknownTask => 404,
        ProtocolErrorCode.Forbidden => 403,
        ProtocolErrorCode.DuplicateTask or ProtocolErrorCode.InvalidState => 409,
        ProtocolErrorCode.Expired => 410,
        ProtocolErrorCode.AgentOffline or ProtocolErrorCode.CapacityExceeded or ProtocolErrorCode.DispatchUnavailable => 503,
        _ => 400
    });
}
