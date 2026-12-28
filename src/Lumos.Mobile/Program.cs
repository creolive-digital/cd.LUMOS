using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Lumos.Mobile;
using Lumos.Mobile.Auth;
using Lumos.Mobile.Conversation;
using Lumos.Mobile.Preferences;
using Lumos.Mobile.Voice;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// HttpClient uses the same origin as the WASM app (served from Cloud via LUMOS_MOBILE_WWW_ROOT).
// No owner bearer token or Gemini API key is placed in WASM assets.
builder.Services.AddScoped(sp => new HttpClient
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress),
    Timeout = TimeSpan.FromSeconds(90)
});

// Browser authentication: session checked via /api/browser/session. Never stores tokens locally.
builder.Services.AddScoped<BrowserApiClient>();
builder.Services.AddScoped<BrowserAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<BrowserAuthenticationStateProvider>());
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();

// Scoped conversation state: messages are in-memory only, never cached or stored.
builder.Services.AddScoped<ConversationState>();

builder.Services.AddScoped<PreferenceStore>();

// Scoped voice state: audio is never cached, stored, or persisted.
builder.Services.AddScoped<VoiceState>();

// Scoped wake-word detector: opt-in foreground SpeechRecognition; never starts automatically.
builder.Services.AddScoped<WakeDetectorState>();

await builder.Build().RunAsync();
