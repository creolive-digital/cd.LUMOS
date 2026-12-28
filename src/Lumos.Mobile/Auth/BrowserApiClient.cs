using System.Net;
using System.Net.Http.Json;
using Lumos.Mobile.Conversation;

namespace Lumos.Mobile.Auth;

/// <summary>HttpClient wrapper for browser-authenticated Cloud API calls. Tokens are in-memory only; never in storage.</summary>
public sealed class BrowserApiClient(HttpClient http)
{
    private string? _antiforgeryToken;

    /// <summary>Checks session state. Returns null on network error.</summary>
    public async Task<SessionInfo?> GetSessionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var info = await http.GetFromJsonAsync<SessionInfo>("/api/browser/session", cancellationToken);
            if (info?.IsAuthenticated == true && info.AntiforgeryToken is not null)
                _antiforgeryToken = info.AntiforgeryToken;
            if (info?.IsAuthenticated != true) _antiforgeryToken = null;
            return info;
        }
        catch { return null; }
    }

    /// <summary>Authenticates with password. Returns false on failure or network error.</summary>
    public async Task<bool> LoginAsync(string password, CancellationToken cancellationToken = default)
    {
        try
        {
            // Fetch a pre-auth token before submitting the password (CSRF protection on the login form).
            var preAuthToken = await GetPreAuthTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/browser/login")
            {
                Content = JsonContent.Create(new { password })
            };
            if (preAuthToken is not null)
                request.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuthToken);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return false;
            var info = await response.Content.ReadFromJsonAsync<SessionInfo>(cancellationToken);
            if (info?.AntiforgeryToken is not null) _antiforgeryToken = info.AntiforgeryToken;
            return info?.IsAuthenticated == true && _antiforgeryToken is not null;
        }
        catch { return false; }
    }

    /// <summary>Logs out and clears the session token from memory.</summary>
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/browser/logout");
            AddAntiforgery(request);
            await http.SendAsync(request, cancellationToken);
        }
        catch { }
        finally { _antiforgeryToken = null; }
    }

    private async Task<string?> GetPreAuthTokenAsync(CancellationToken cancellationToken)
    {
        try
        {
            var r = await http.GetFromJsonAsync<PreAuthResponse>("/api/browser/antiforgery", cancellationToken);
            return r?.PreAuthToken;
        }
        catch { return null; }
    }

    private sealed record PreAuthResponse(string? PreAuthToken);

    // --- Device and task API (Task03.08) ---

    /// <summary>Lists connected devices; returns null when unauthorized or unavailable.</summary>
    public async Task<BrowserDeviceList?> ListDevicesAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<BrowserDeviceList>("/api/browser/devices", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Lists recent tasks; returns null when unauthorized or unavailable.</summary>
    public async Task<BrowserTaskList?> ListTasksAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<BrowserTaskList>("/api/browser/tasks", cancellationToken); }
        catch { return null; }
    }

    // --- Conversation API ---

    /// <summary>Lists server conversation summaries; returns null when unauthorized or unavailable.</summary>
    public async Task<BrowserConversationList?> ListConversationsAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<BrowserConversationList>("/api/browser/conversations", cancellationToken); }
        catch { return null; }
    }
    /// <summary>Opens a server conversation by ID; returns null on failure.</summary>
    public async Task<BrowserConversationOutcome?> OpenConversationAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<BrowserConversationOutcome>($"/api/browser/conversations/{id}", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Creates a new conversation session.</summary>
    public async Task<BrowserConversationOutcome?> CreateConversationAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/conversations", new { });
            var response = await http.SendAsync(request, cancellationToken);
            return await response.Content.ReadFromJsonAsync<BrowserConversationOutcome>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Sends a message in an existing conversation.</summary>
    public async Task<BrowserConversationOutcome?> SendMessageAsync(
        Guid conversationId, string text, bool enableTools, int maxOutputTokens = 512,
        bool authorizeTransientFailover = false, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost(
                $"/api/browser/conversations/{conversationId}/messages",
                new { text, maxOutputTokens, authorizeTransientFailover, enableTools });
            var response = await http.SendAsync(request, cancellationToken);
            return await response.Content.ReadFromJsonAsync<BrowserConversationOutcome>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Deletes a conversation session.</summary>
    public async Task<bool> DeleteConversationAsync(Guid conversationId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete,
                $"/api/browser/conversations/{conversationId}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Returns provider health for the status view.</summary>
    public async Task<BrowserProviderHealthResponse?> GetProviderHealthAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<BrowserProviderHealthResponse>("/api/browser/providers/health", cancellationToken); }
        catch { return null; }
    }

    private HttpRequestMessage AuthorizedPost(string path, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        AddAntiforgery(request);
        return request;
    }

    private void AddAntiforgery(HttpRequestMessage request)
    {
        if (_antiforgeryToken is not null)
            request.Headers.TryAddWithoutValidation("X-XSRF-Token", _antiforgeryToken);
    }

    /// <summary>True when the client has a valid antiforgery token (session is active).</summary>
    public bool HasSession => _antiforgeryToken is not null;

    /// <summary>Clears the in-memory session token without calling logout.</summary>
    public void ClearLocalSession() => _antiforgeryToken = null;
}
