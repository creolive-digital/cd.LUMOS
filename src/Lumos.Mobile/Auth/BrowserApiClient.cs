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

    /// <summary>Authenticates with email and password. Returns false on failure or network error.</summary>
    public async Task<bool> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        try
        {
            // Fetch a pre-auth token before submitting the password (CSRF protection on the login form).
            var preAuthToken = await GetPreAuthTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/browser/login")
            {
                Content = JsonContent.Create(new { email, password })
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

    /// <summary>Legacy password-only login for owners without an account. Returns false on failure or network error.</summary>
    public async Task<bool> LoginAsync(string password, CancellationToken cancellationToken = default)
        => await LoginAsync(string.Empty, password, cancellationToken);

    /// <summary>Returns whether account registration is currently open (no accounts exist). Null on error.</summary>
    public async Task<bool?> GetRegistrationOpenAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var r = await http.GetFromJsonAsync<RegistrationStatusResponse>("/api/browser/registration-status", cancellationToken);
            return r?.RegistrationOpen;
        }
        catch { return null; }
    }

    /// <summary>Registers the first account. On success, captures the auto-login session and returns true.</summary>
    public async Task<bool> RegisterAsync(string email, string displayName, string password, CancellationToken cancellationToken = default)
    {
        try
        {
            var preAuthToken = await GetPreAuthTokenAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/browser/register")
            {
                Content = JsonContent.Create(new { email, displayName, password })
            };
            if (preAuthToken is not null)
                request.Headers.TryAddWithoutValidation("X-Pre-Auth-Token", preAuthToken);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return false;
            var result = await response.Content.ReadFromJsonAsync<RegisterResponse>(cancellationToken);
            if (result?.AntiforgeryToken is not null) _antiforgeryToken = result.AntiforgeryToken;
            return result?.IsAuthenticated == true;
        }
        catch { return false; }
    }

    private sealed record RegistrationStatusResponse(
        [property: System.Text.Json.Serialization.JsonPropertyName("registrationOpen")] bool RegistrationOpen);

    private sealed record RegisterResponse(
        [property: System.Text.Json.Serialization.JsonPropertyName("isAuthenticated")] bool IsAuthenticated,
        [property: System.Text.Json.Serialization.JsonPropertyName("antiforgeryToken")] string? AntiforgeryToken);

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


    /// <summary>Returns provider health for the status view.</summary>
    public async Task<BrowserProviderHealthResponse?> GetProviderHealthAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<BrowserProviderHealthResponse>("/api/browser/providers/health", cancellationToken); }
        catch { return null; }
    }

    // --- Profile API (Phase 04) ---

    /// <summary>Gets the owner profile; returns null on failure.</summary>
    public async Task<OwnerProfileDto?> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<OwnerProfileDto>("/api/browser/profile", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Updates profile fields (patch semantics); returns updated profile or null on failure.</summary>
    public async Task<OwnerProfileDto?> UpdateProfileAsync(object patch, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPut("/api/browser/profile", patch);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<OwnerProfileDto>(cancellationToken);
        }
        catch { return null; }
    }

    // --- Memory API (Phase 04) ---

    /// <summary>Lists memory records with optional filter; returns null on failure.</summary>
    public async Task<MemoryListDto?> ListMemoriesAsync(string? category = null, bool? confirmed = null,
        int offset = 0, int limit = 50, CancellationToken cancellationToken = default)
    {
        try
        {
            var q = $"/api/browser/memory?offset={offset}&limit={limit}";
            if (category is not null) q += $"&category={Uri.EscapeDataString(category)}";
            if (confirmed.HasValue) q += $"&confirmed={confirmed.Value}";
            return await http.GetFromJsonAsync<MemoryListDto>(q, cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Creates a new explicit memory record; returns created record or null on failure.</summary>
    public async Task<MemoryRecordDto?> CreateMemoryAsync(CreateMemoryRequest body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/memory", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<MemoryRecordDto>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Updates a memory record; returns true on success.</summary>
    public async Task<bool> UpdateMemoryAsync(Guid id, UpdateMemoryRequest patch, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPut($"/api/browser/memory/{id}", patch);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Deletes a memory record permanently; returns true on success.</summary>
    public async Task<bool> DeleteMemoryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/browser/memory/{id}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Returns pending AI memory suggestions; returns null on failure.</summary>
    public async Task<MemoryRecordDto[]?> GetMemorySuggestionsAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<MemoryRecordDto[]>("/api/browser/memory/suggestions", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Confirms an AI-suggested memory; returns true on success.</summary>
    public async Task<bool> ConfirmSuggestionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost($"/api/browser/memory/suggestions/{id}/confirm", new { });
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Rejects (deletes) an AI-suggested memory; returns true on success.</summary>
    public async Task<bool> RejectSuggestionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/browser/memory/suggestions/{id}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Searches memory records by keyword; returns null on failure.</summary>
    public async Task<MemoryRecordDto[]?> SearchMemoryAsync(string query, int limit = 10, CancellationToken cancellationToken = default)
    {
        try
        {
            return await http.GetFromJsonAsync<MemoryRecordDto[]>(
                $"/api/browser/memory/search?q={Uri.EscapeDataString(query)}&limit={limit}", cancellationToken);
        }
        catch { return null; }
    }

    // --- Persistent Conversation History API (Phase 04) ---

    /// <summary>Lists persistent conversation history; returns null on failure.</summary>
    public async Task<PersistentConversationListDto?> ListConversationHistoryAsync(int offset = 0, int limit = 50, CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<PersistentConversationListDto>($"/api/browser/history?offset={offset}&limit={limit}", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Gets messages for a persistent conversation; returns null on failure.</summary>
    public async Task<PersistentMessageDto[]?> GetConversationMessagesAsync(Guid id, int offset = 0, int limit = 100, CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<PersistentMessageDto[]>($"/api/browser/history/{id}/messages?offset={offset}&limit={limit}", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Renames a persistent conversation; returns true on success.</summary>
    public async Task<bool> RenameConversationHistoryAsync(Guid id, string title, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPut($"/api/browser/history/{id}/title", new { title });
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Deletes a persistent conversation; returns true on success.</summary>
    public async Task<bool> DeleteConversationHistoryAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/browser/history/{id}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    // --- Phase 05: Capabilities ---

    /// <summary>Lists capabilities for a device; returns null on failure.</summary>
    public async Task<CapabilityListDto?> GetCapabilitiesAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<CapabilityListDto>($"/api/browser/capabilities?deviceId={Uri.EscapeDataString(deviceId)}", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Lists recent capability executions; returns null on failure.</summary>
    public async Task<CapabilityExecutionListDto?> GetCapabilityExecutionsAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<CapabilityExecutionListDto>("/api/browser/capabilities/executions", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Gets a capability execution by request ID; returns null on failure.</summary>
    public async Task<CapabilityExecutionDto?> GetCapabilityExecutionAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<CapabilityExecutionDto>($"/api/browser/capabilities/executions/{requestId}", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Submits a capability execution request; returns the created execution or null on failure.</summary>
    public async Task<CapabilityExecutionDto?> SubmitCapabilityAsync(object body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/capabilities/submit", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<CapabilityExecutionDto>(cancellationToken);
        }
        catch { return null; }
    }

    // --- Phase 05: Scheduler ---

    /// <summary>Lists scheduled tasks; returns null on failure.</summary>
    public async Task<ScheduledTaskListDto?> GetScheduledTasksAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<ScheduledTaskListDto>("/api/browser/scheduler/tasks", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Creates a scheduled task; returns the created task or null on failure.</summary>
    public async Task<ScheduledTaskDto?> CreateScheduledTaskAsync(object body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/scheduler/tasks", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<ScheduledTaskDto>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Updates a scheduled task; returns the updated task or null on failure.</summary>
    public async Task<ScheduledTaskDto?> UpdateScheduledTaskAsync(Guid id, object body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPut($"/api/browser/scheduler/tasks/{id}", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<ScheduledTaskDto>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Deletes a scheduled task; returns true on success.</summary>
    public async Task<bool> DeleteScheduledTaskAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/browser/scheduler/tasks/{id}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Lists reminders; returns null on failure.</summary>
    public async Task<ReminderListDto?> GetRemindersAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<ReminderListDto>("/api/browser/scheduler/reminders", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Creates a reminder; returns the created reminder or null on failure.</summary>
    public async Task<ReminderDto?> CreateReminderAsync(object body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/scheduler/reminders", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<ReminderDto>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Updates a reminder; returns the updated reminder or null on failure.</summary>
    public async Task<ReminderDto?> UpdateReminderAsync(Guid id, object body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPut($"/api/browser/scheduler/reminders/{id}", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<ReminderDto>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Deletes a reminder; returns true on success.</summary>
    public async Task<bool> DeleteReminderAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/browser/scheduler/reminders/{id}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    // --- Phase 05: Workflows ---

    /// <summary>Lists workflow definitions; returns null on failure.</summary>
    public async Task<WorkflowDefinitionListDto?> GetWorkflowDefinitionsAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<WorkflowDefinitionListDto>("/api/browser/workflows", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Creates a workflow definition; returns the created definition or null on failure.</summary>
    public async Task<WorkflowDefinitionDto?> CreateWorkflowDefinitionAsync(object body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/workflows", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<WorkflowDefinitionDto>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Deletes a workflow definition; returns true on success.</summary>
    public async Task<bool> DeleteWorkflowDefinitionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/browser/workflows/{id}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    // --- Phase 05: Approvals ---

    /// <summary>Lists pending action approval requests; returns null on failure.</summary>
    public async Task<ActionApprovalListDto?> GetPendingApprovalsAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<ActionApprovalListDto>("/api/browser/approvals", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Lists recent (resolved) action approvals; returns null on failure.</summary>
    public async Task<ActionApprovalListDto?> GetRecentApprovalsAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<ActionApprovalListDto>("/api/browser/approvals/recent", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Gets a specific approval request by ID; returns null on failure.</summary>
    public async Task<ActionApprovalDto?> GetApprovalAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<ActionApprovalDto>($"/api/browser/approvals/{id}", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Approves an action and returns the single-use token; returns null on failure.</summary>
    public async Task<ApproveActionResponse?> ApproveActionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost($"/api/browser/approvals/{id}/approve", new { });
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<ApproveActionResponse>(cancellationToken);
        }
        catch { return null; }
    }

    /// <summary>Denies an action approval request; returns true on success.</summary>
    public async Task<bool> DenyActionAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost($"/api/browser/approvals/{id}/deny", new { });
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Creates a new L3 action approval request; returns the approval ID or null on failure.</summary>
    public async Task<Guid?> CreateApprovalAsync(object body, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/approvals", body);
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            var result = await response.Content.ReadFromJsonAsync<CreateApprovalResponse>(cancellationToken);
            return result?.ApprovalId;
        }
        catch { return null; }
    }

    // --- Milestone 2: Device pairing ---

    /// <summary>Lists registered devices (persistent, from database); returns null on failure.</summary>
    public async Task<RegisteredDeviceListDto?> ListRegisteredDevicesAsync(CancellationToken cancellationToken = default)
    {
        try { return await http.GetFromJsonAsync<RegisteredDeviceListDto>("/api/browser/registered-devices", cancellationToken); }
        catch { return null; }
    }

    /// <summary>Revokes a registered device; returns true on success.</summary>
    public async Task<bool> RevokeDeviceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/browser/registered-devices/{id}");
            AddAntiforgery(request);
            var response = await http.SendAsync(request, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    /// <summary>Creates a device pairing code; returns the code and expiry or null on failure.</summary>
    public async Task<PairingCodeDto?> CreatePairingCodeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = AuthorizedPost("/api/browser/pairing/create", new { });
            var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<PairingCodeDto>(cancellationToken);
        }
        catch { return null; }
    }

    private HttpRequestMessage AuthorizedPut(string path, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        AddAntiforgery(request);
        return request;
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
