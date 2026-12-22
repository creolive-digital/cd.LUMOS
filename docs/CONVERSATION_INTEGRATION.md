# Browser Conversation Integration

Real text conversation for the Blazor WASM client, implemented in Task03.02. The browser sends messages through `/api/browser/conversations/*` to the existing `IConversationService`/`BrainRuntime`/Gemini stack. No conversation history, messages, or provider keys ever reach browser storage.

## Mobile side

### ConversationState (scoped service)

`src/Lumos.Mobile/Conversation/ConversationState.cs`

| Member | Description |
|---|---|
| `ConversationPhase` enum | `Idle`, `Sending`, `Error` — only `Sending` is set before a confirmed server response |
| `ConversationId` | Active session GUID; null before first create |
| `Messages` | Bounded read-only list of `BrowserConversationMessage` |
| `LastError` | Human-readable error; null when phase is Idle |
| `Changed` event | UI components subscribe on `OnInitialized`, unsubscribe on `Dispose` |
| `CreateAsync()` | Creates a session via POST; moves to Idle on success |
| `SendAsync(text, enableTools)` | Sends a message; auto-creates session if none exists |
| `NewConversationAsync()` | Clears current state and creates a new session |
| `ClearLocalState()` | In-memory only; called on logout without touching the server |

### BrowserApiClient

`src/Lumos.Mobile/Auth/BrowserApiClient.cs` — single-HttpClient service with in-memory antiforgery token.

- `LoginAsync(password)` → fetches pre-auth token via `GET /api/browser/antiforgery` first; sends `X-Pre-Auth-Token` header; stores antiforgery token from response body on success
- `GetSessionAsync()` → GET /api/browser/session
- `CreateConversationAsync()` → POST /api/browser/conversations with X-XSRF-Token
- `SendMessageAsync(conversationId, text, enableTools, ...)` → POST /api/browser/conversations/{id}/messages
- `DeleteConversationAsync(conversationId)` → DELETE with X-XSRF-Token
- `LogoutAsync()` → adds `X-XSRF-Token` antiforgery header before POST /api/browser/logout; clears local token
- `ClearLocalSession()` → clears in-memory antiforgery token (no server call)

### Chat.razor

`src/Lumos.Mobile/Pages/Chat.razor`

- `<AuthorizeView>` gates the entire chat UI; unauthenticated users see a sign-in prompt
- Subscribes to `ConversationState.Changed` via `OnInitialized`; unsubscribes in `Dispose`
- Enter sends the message; Shift+Enter inserts a newline (`HandleKeyDown`)
- Tool opt-in checkbox (default off): passes `enableTools` to `ConversationState.SendAsync`
- Phase indicator: `ConversationPhase.Sending` shows animated typing indicator (`.typing-indicator`)
- Message bubbles: `.message-bubble.user` (right) / `.message-bubble.assistant` (left)

## Message flow

```
Chat.razor.SendAsync(text)
  → ConversationState.SendAsync(text, enableTools)
    → BrowserApiClient.SendMessageAsync(conversationId, text, enableTools)
      → POST /api/browser/conversations/{id}/messages
           X-XSRF-Token: <token>
           { "text": "...", "enableTools": false }
        → BrowserConversationEndpoints.SendAsync(...)
          → BrowserEndpoints.IsAntiforgeryValid() → pass
          → IConversationService.SendAuthorizedAsync(caller, conversationId, request, ct)
            → BrainRuntime → FunctionCallOrchestrator → Gemini API
          ← ConversationOutcome { Status=Succeeded, Session={Messages=[...]} }
      ← BrowserConversationOutcome { Status=Succeeded, Session={...} }
    ← ConversationState.Messages = outcome.Session.Messages
    ← ConversationState.Phase = Idle
  → Changed?.Invoke()
← Chat.razor re-renders
```

## Tool integration

The `enableTools` flag is per-message. When true, the `BrowserOwner` role allows the `FunctionCallOrchestrator` to execute the same registered tools as the owner bearer path (`list_connected_devices`, `system_ping`). The `BrowserOwner` role is set via claims in `BrowserAuthenticationHandler` and checked in `BrowserConversationEndpoints.SendAsync`:

```csharp
var caller = new ConversationCaller(BrowserOwner(user), user.IsInRole("BrowserOwner"));
```

## What is never persisted

- Conversation IDs, message content, and timestamps: in-memory only in `ConversationState`
- Provider usage, tool execution evidence: never sent to or stored by the browser
- Session history: cleared on logout — `Login.razor.LogoutAsync()` calls `Conversation.ClearLocalState()` before `AuthState.NotifyLogout()`
- Service worker: never caches `/api/` responses (existing exclusion from Task03.01)

## Provider health view

`GET /api/browser/providers/health` → `BrowserConversationEndpoints.HealthAsync` → `ConversationEndpoints.MonitorPublicAsync` → same as the owner bearer `/api/providers/health` path, requires `BrowserOwner` policy.

Response includes `configurationStatus` and per-provider `health`/`circuit` without credentials or model details.
