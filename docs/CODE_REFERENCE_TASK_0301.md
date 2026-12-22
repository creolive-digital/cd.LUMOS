# Task03.01 — exact mobile code and configuration reference

All source paths below are repository-relative. Existing public APIs, task protocols, authentication and execution gates are unchanged. New application components are public partial classes in namespace Lumos.Mobile (App), Lumos.Mobile.Layout (MainLayout), Lumos.Mobile.Pages and Lumos.Mobile.Components. Each Razor class has an XML-documented .razor.cs declaration; parameters/methods have XML comments in Razor or C#. No backend endpoint is added.

## Shared behavior profiles

**UI profile:** Input is typed component parameters/local navigation, output is escaped DOM and optional local EventCallback. No backend I/O, session grant, model/tool execution, media permission, private-data persistence or raw HTML. No intentional public exceptions; unexpected render/handler faults go to MainLayout ErrorBoundary/ErrorState, not raw exception UI. State is per component unless explicitly supplied by PreferenceStore. Rendering is synchronous/cancellable only through framework component lifetime; appearance I/O profile below applies to handlers. Related browser assertions are in Verify-MobileBrowser.mjs; route/credential/disabled/fallback guards are MobileFoundationTests.

**Preference profile:** All storage is untrusted, closed schema/version/enums/bounds; only nonsecret avatar/language/motion. Invalid reads return defaults, invalid updates throw ArgumentException before I/O; storage JSException/InvalidOperationException becomes explicit memory-only state. CancellationToken cancels gate/JS I/O and propagates OperationCanceledException. There is no network request/deadline/retry; JS localStorage functions are synchronous and interop uses the framework timeout. Sequential gate protects async updates. No raw storage/exception logging. Examples: await store.InitializeAsync(token); await store.UpdateAsync(store.Current with { Avatar = AvatarChoice.Male }, token). Related tests: PreferencesRoundTrip, CorruptedPreferencesRecover, OversizeAndInvalidEnumsAreRejected, SelectionSwitchesPersistsAndNotifies, CorruptedStorageRecovers, UnavailableStorageUsesTabMemory, PreferenceCancellationPropagates, PreferenceUpdatesAreSerialized; actual browser reload/corruption/motion assertions.

**Static worker profile:** Inputs are trusted build manifest plus untrusted browser requests; output is exact public shell response or no interception. No user/API response caching, runtime writes, credential-bearing reads or offline replay. Exceptions during install fail installation rather than installing a partial shell; registration rejection only sets a nonsecret offlineShell=unavailable DOM flag. Network/cache errors remain browser failures, not fabricated success. No application retry/queue/cancellation; browser owns request lifetime. Node tests execute actual worker functions; real published browser verifies install/control/cache/offline shell.

**Development test profile:** Fixed local public artifacts/synthetic storage; no credentials, AI/provider calls or owner profiles. Bounded assertions fail nonzero; only owned test servers/browser are eligible for cleanup. Errors are ordinary local assertion failures with no provider exception payload. Examples and actual results are in DEV_LOG/RUNBOOK.

## Project, startup and dependency boundaries

| Exact entry | Path | Input/output/effects/errors/security/tests |
|---|---|---|
|Lumos.Mobile.csproj, Microsoft.NET.Sdk.BlazorWebAssembly|src/Lumos.Mobile/|net10.0/C#14/nullable/implicit usings/XML docs; OverrideHtmlAssetPlaceholders=true; ServiceWorkerAssetsManifest=service-worker-assets.js; ServiceWorker item maps development JS to published JS. No ProjectReference; ProjectReferencesRespectLayerBoundaries adds the seventh row|
|Top-level async entry (compiler-generated Main)|src/Lumos.Mobile/Program.cs|WebAssemblyHostBuilder.CreateDefault(args); mounts App at #app and HeadOutlet at head::after; registers AddScoped<PreferenceStore>(); RunAsync runs browser UI lifetime. Framework startup exceptions use Blazor startup failure UI; no HttpClient/auth/provider/env resolver registration|
|App : ComponentBase|src/Lumos.Mobile/App.razor + .razor.cs|Router AppAssembly=typeof(App).Assembly, NotFoundPage=typeof(Pages.NotFound), RouteView DefaultLayout=MainLayout, FocusOnNavigate Selector=h1; framework parameters, no custom public methods; routes below|
|MainLayout : LayoutComponentBase, IDisposable|src/Lumos.Mobile/Layout/MainLayout.razor + .razor.cs|Inherited Body; injected PreferenceStore; shell/header/navigation/footer/LoadingState/ErrorBoundary. No auth state|
|protected override void MainLayout.OnInitialized()|same|Subscribes Refresh; no inputs/output or I/O; component lifetime only|
|protected override Task MainLayout.OnAfterRenderAsync(bool firstRender)|same|First render awaits InitializeAsync(_lifetime.Token); not repeated; preference profile; store notification rerenders|
|private void MainLayout.Refresh()|same|Schedules StateHasChanged through InvokeAsync; no private data or I/O; callback after load/update|
|public void MainLayout.Dispose()|same|Unsubscribes Changed, cancels/disposes lifetime CTS; no external processes or storage deletion|
|launchSettings profiles.http|src/Lumos.Mobile/Properties/launchSettings.json|Project command, dotnetRunMessages=true, launchBrowser=false, applicationUrl=http://127.0.0.1:5180; inspectUri framework debug proxy; ASPNETCORE_ENVIRONMENT=Development. Local app only, no backend credentials|
|Mobile test compile links|tests/Lumos.Tests/Lumos.Tests.csproj|Preferences/*.cs and Avatars/AvatarAssets.cs compile as the actual same source in Tests; no Mobile→backend reference or test dependency shipped in WASM|

Direct dependencies: Microsoft.AspNetCore.Components.WebAssembly10.0.16 (browser framework) and Microsoft.AspNetCore.Components.WebAssembly.DevServer10.0.16 (PrivateAssets=all, local tooling only). SDK remains10.0.404, selected explicitly by existing global.json. No runtime/system upgrade or third-party UI/test package. Resolved transitive inventory is recorded in DEV_LOG_TASK_0301_COMMANDS; Validation10.0.16 fixes the initial template advisory without suppression. Framework-internal SDK packs remain10.0.15; installed shared ASP.NET runtime maintenance is a separate open issue, not fixed by browser NuGet references.

## Appearance model and storage

All first entries are namespace Lumos.Mobile.Preferences.

| Exact signature/member | Source | Purpose, inputs/outputs and behavior |
|---|---|---|
|public enum AvatarChoice { Male, Female }|src/Lumos.Mobile/Preferences/UiPreferences.cs|Closed approved static concept choice; not an identity/auth/voice setting|
|public enum DisplayLanguage { English, Sinhala, Mixed }|same|Nonsecret preference; does not claim full translated UI/voice compatibility|
|public sealed record UiPreferences(AvatarChoice Avatar, DisplayLanguage Language, bool ReducedMotion)|same|Immutable three-value aggregate; constructor merely carries values, validate at trust/storage boundary; positional public init properties have matching types|
|public static UiPreferences UiPreferences.Default { get; }|same|Female/English/false; system CSS motion preference still honored|
|public static class PreferenceCodec|same|Closed schema helper, preference profile; no external dependencies beyond System.Text.Json/BCL|
|public const int PreferenceCodec.MaximumLength = 256|same|UTF-16 string bound for input/output and JS bridge|
|public static bool PreferenceCodec.IsValid(UiPreferences value)|same|Null/unknown enum returns false; no effects/exceptions/I/O|
|public static UiPreferences PreferenceCodec.Decode(string? json)|same|Validates JSON object exactly version/avatar/language/reducedMotion; max depth2/length256, version1, no duplicates/extras/numeric enums; null/malformed/unknown gives Default; catches JsonException/InvalidOperationException; no I/O/cancellation required|
|public static string PreferenceCodec.Encode(UiPreferences value)|same|Produces exact small JSON; invalid/null input throws ArgumentException; no other state is serialized; no I/O|
|public sealed record StorageSnapshot(string? Value, bool Available)|src/Lumos.Mobile/Preferences/PreferenceStore.cs|JS interop read DTO; untrusted Value never exposed as UI/error text; Available controls persistence notice|
|public sealed class PreferenceStore(IJSRuntime javascript)|same|Scoped facade/serialized state; DI dependency only JS runtime; semaphore and in-memory values, preference profile|
|public UiPreferences Current { get; private set; }|same|Validated effective values, Default initially; not session state|
|public bool IsReady { get; private set; }|same|Initial load attempt completed; no implication of backend readiness|
|public bool StorageAvailable { get; private set; }|same|Latest storage accessibility status, initially true until load; explicit this-tab-only UI on failure|
|public event Action? Changed|same|Post-load/update UI notification outside semaphore; subscribers must unsubscribe; no secret payload|
|public Task InitializeAsync(CancellationToken cancellationToken = default)|same|Gate; load at most once via lumosPreferences.read, Decode, readiness and notification; cancellation propagates, storage errors safe; no automatic repair write|
|public Task UpdateAsync(UiPreferences value, CancellationToken cancellationToken = default)|same|Encode validates first; gate→fixed JS write→Current→Changed; storage failures still update memory; cancellation before completion can abort state update; no cross-tab/account sync|

Storage example: {"version":1,"avatar":"Male","language":"Mixed","reducedMotion":true}. All persisted content is public appearance, not user text.

## Static avatar boundary

Namespace Lumos.Mobile.Components, src/Lumos.Mobile/Avatars/AvatarAssets.cs:

| Exact signature | Inputs/outputs/effects/errors/security/tests |
|---|---|
|public enum PortraitSize { Hero, Thumbnail }|Layout only; no rendering capability, deadline or side effect|
|public static class AvatarAssets|Application-owned image allowlist/import metadata, no directory/network lookup|
|public const bool MaleImported = true; public const bool FemaleImported = true|Exact owner-approved PNGs imported unchanged,1086x1448 each; original hashes in AVATAR_ASSET_SPEC and regression tests; never a security/authorization gate|
|public static bool IsAvailable(AvatarChoice choice)|Known imported flag, false for unknown enum; no exception/I/O|
|public static string Path(AvatarChoice choice)|Male→images/avatars/lumos-avatar-male.png, otherwise female default path; never model/user URL; no I/O|
|Asset files/root copy|wwwroot/images/lumos-logo.png is byte-identical1254x1254 approved root logo; original hash preserved; AvatarAssets paths exact expected names; tests ApprovedAssetPathsAndImportFlagsAgree and ManifestAndBrandingAreConsistent|

AvatarPortrait is the sole replacement seam for a future disposable GLB/JS renderer; none is implemented. Proposed JS API is explicitly future-only in AVATAR_ENGINE.

## Reusable components

Paths are src/Lumos.Mobile/Components/<Name>.razor and .razor.cs. All classes are public partial <Name> : ComponentBase and follow UI profile. Razor parameters are public get/set [Parameter] properties. Except those listed, components have no custom parameters/methods or I/O.

| Class | Exact parameters/signatures | Responsibility, flow/example and tests |
|---|---|---|
|Icon|string Name = "circle"; private string Path|Fixed switch maps home/chat/devices/tasks/shield/settings/mic/arrow/audio/plus/download/user/check to safe SVG d; unknown→circle; decorative aria-hidden. Example <Icon Name="chat" />; browser navigation/buttons|
|ConnectionIndicator|None|Always Not connected with neutral dot; no backend probe; shared header/chat|
|AssistantStateIndicator|None|Preview · voice unavailable; no listening/thinking/execution claim|
|LumosHeader|None|Approved logo/name/local preview + disconnected/settings links; browser branding/image/network checks|
|LumosBottomNavigation|None|Five typed framework NavLinks Home/Chat/Devices/Tasks/Settings, active-route state; no task/action dispatch|
|AvatarPortrait|AvatarChoice Choice = Female; PortraitSize Size = Hero; protected override void OnParametersSet(); private void ImageFailed()|Choice/import flag selects exact static image; otherwise explicit placeholder; Choice change resets image failure; image error sets local fallback, no retry. Example <AvatarPortrait Choice="AvatarChoice.Male" />; browser actual approved image decoding/contain rendering and injected load-error fallback; exact path/handler guards|
|AvatarSelector|AvatarChoice Selected; EventCallback<AvatarChoice> SelectedChanged|fieldset/legend, two enum buttons/aria-pressed; callback only, parent owns persistence. Example <AvatarSelector Selected="..." SelectedChanged="SelectAsync" />; actual-browser Male/Female/settings/reload assertions|
|VoiceWaveform|None; private static readonly int[] Heights|29 static bars with bounded predefined heights; accessible inactive description; no animation loop/audio|
|VoiceControlPanel|None|Disabled mic with aria-describedby; chat/audio settings links; browser disabled/first-viewport checks; no media calls|
|EmptyState|string IconName = "shield"; string Label = "NOT CONNECTED"; string Title = ""; string Description = ""; RenderFragment? ChildContent|Escaped explanation + local reviewed links; per-instance unique heading ID; no data fetch; shared honest feature states|
|SettingsSection|string Title = ""; string Description = ""; string IconName = "settings"; RenderFragment? ChildContent|Accessible grouped settings content; icon/title/help/local controls; no storage itself|
|InstallAppPrompt|None|Browser menu/iOS Safari instructions; no assumption/install event/session/permission; availability browser dependent|
|LoadingState|None|role=status preference load only, not an operation progress claim|
|ErrorState|None|Sanitized render failure and reload link, no exception details or authentication grant|

All strings render through Razor escaping and fixed SVG mapping. RenderFragment content is authored code, never model-provided HTML. Invalid Choice cannot yield arbitrary paths; imported-but-broken image uses ImageFailed fallback. No component has a backend deadline; async preference callbacks use preference profile.

## Page routes and handlers

Paths src/Lumos.Mobile/Pages/<Name>.razor and .razor.cs; public partial <Name> : ComponentBase. No custom public parameters. Input is route and injected PreferenceStore only where listed. Output is local DOM under MainLayout; UI profile applies. RequiredRouteExists covers9 advertised routes; browser covers actual routing plus unknown fallback.

| Class / exact route | Dependencies and private signatures | Purpose, side effects/errors/security/example |
|---|---|---|
|Home /|PreferenceStore; none|Current selected portrait, no backend; <Home /> via route; inactive voice and disconnected state|
|Onboarding /onboarding|None|Welcome/splash introduction, asset/install/choice navigation; no stored onboarding/session flag|
|Avatars /avatars|PreferenceStore; private Task SelectAsync(AvatarChoice choice)|UpdateAsync(Current with Avatar=choice); validation/storage/cancellation profile; no identity/auth change|
|Chat /chat|None|Empty shell with disabled textarea/send; no conversations stored, fabricated or sent|
|Devices /devices|None|Unknown/not-connected status; no fake IDs/presence|
|Tasks /tasks|None|No task data/execution; link to approval boundary|
|Approvals /approvals|None|Cannot approve/reject/cancel; existing Owner boundary/Codex gate explicitly preserved|
|Login /login|None|Disabled sign-in and security help, no credential inputs/handler or session claims|
|Settings /settings (fragment #audio)|PreferenceStore; private Task SelectAvatarAsync(AvatarChoice choice); private Task ChangeLanguageAsync(ChangeEventArgs args); private Task ChangeMotionAsync(ChangeEventArgs args)|Typed enum parsing/membership; bool motion; invalid language ignored; exact closed preferences only. LanguageUI English currently. Fixed checkbox uses actual boolean Razor binding. Related browser switch/language/motion/storage checks|
|NotFound /not-found and Router fallback|None|Unknown route displays safe home recovery, no API call. Offline worker handles only known public routes; online static host supports extensionless unknown route recovery|

Handlers return Task completion, not AI/task success. Their I/O is only PreferenceStore.UpdateAsync and its documented errors; no token argument exposed to the user, no automatic retry/replay.

## HTML, manifest, JavaScript and service worker

| Exact entry/property/signature | Source | Contract and security behavior |
|---|---|---|
|HTML entry|src/Lumos.Mobile/wwwroot/index.html|lang=en, charset=utf-8; viewport width=device-width,initial-scale=1,viewport-fit=cover; base=/; navy theme, app title/description/apple title; CSS/manifest/original PNG; generated .NET import map/fingerprinted bootstrap; external fixed preference/registration scripts; loading splash, noscript and sanitized error UI|
|Manifest fields id,name,short_name,description,start_url,scope,display,background_color,theme_color,lang,icons|wwwroot/manifest.webmanifest|/; LUMOS Personal AI; LUMOS; tagline/local foundation; /; /; standalone; #070D18 twice; en; PNG images/lumos-logo.png sizes1254x1254 purpose any. No maskable claim, credential/config or API URL|
|window.lumosPreferences.read(): { value: string|null, available: boolean }|wwwroot/js/preferences.js|Fixed key lumos.ui-preferences.v1; max256 chars, missing/oversize→null, storage exception→available:false; sync no cancellation/timeout; C# revalidates all content|
|window.lumosPreferences.write(value: string): boolean|same|Only bounded string accepted; fixed-key setItem, no other storage writes; errors→false. Application calls only Encode output; not a security boundary against a compromised browser|
|Registration top-level block|wwwroot/js/register-worker.js|Feature-detect serviceWorker, register fixed script with updateViaCache:none; rejected registration sets data-offline-shell unavailable, no raw log; no install prompt/skipWaiting or auth|
|Development install listener|wwwroot/service-worker.js|No-op install only; no cache/fetch handler/offline behavior|
|function staticPath(url: URL): string|null|wwwroot/service-worker.published.js|Static worker profile; same origin/scope/no query; exact shellFiles or fixed framework extensions; no arbitrary JSON cache|
|async function installShell(): Promise<void>|same|Build manifest filtered by staticPath; integrity-checked no-cache/omit-credentials precache; failure leaves previous shell, no partial activation|
|async function activateShell(): Promise<void>|same|Delete only previous lumos-shell- versions; no claim/forced waiting override|
|async function readShell(request: Request, navigation: boolean): Promise<Response>|same|Known-route index or exact cached asset, network fallback; no runtime writes|
|fetch/install/activate listeners|same|Fetch guard method GET, no Authorization, same origin/scope, no search; known routes or manifest asset URL only; others no respondWith; no sync/queue/replay|
|prefix/cacheName/baseUrl/routePaths/shellFiles/assets/assetUrls|same|Constants from scope and hash/version build manifest; exact route/static sets in source; generated assets manifest not handwritten runtime configuration|
|CSS variables/media rules|wwwroot/css/app.css|Full token catalog UI_DESIGN_SYSTEM;700/1000/380px/short-landscape and OS/user reduced motion; no loops, media permission, remote font or avatar engine|

Example of offline boundary: GET /settings navigation→public index shell; GET /api/tasks/123 or any POST/Authorization/query→no worker interception. All9 tests in Verify-MobileShell.mjs plus published browser control/offline evidence apply.

## Development verification scripts — exact functions and dependencies

Node24.13.1 and installed Chrome159.0.8154.113 were discovered. Scripts add no NuGet/npm/browser packages and do not install/update anything.

**scripts/Verify-MobileShell.mjs**, invoke node --test scripts/Verify-MobileShell.mjs:
- function preferenceFixture(storage): frozen interop object — actual JS in vm synthetic window, storage errors/bounds tested.
- function workerFixture(): {listeners,requests,cache,network,deleted} — actual worker with synthetic manifest/cache; Cache.match returns cloned responses like the real API.
- async function lifecycle(worker,name): Promise<void> — awaits actual install/activate waitUntil, no transport/timers.
- async function dispatch(worker,path,{method="GET",mode="cors",headers={}}={}): Promise<Response|null> — synthetic event proving excluded request has no interception.
- Nine named node:test cases cover key/schema boundary, unavailable/oversize storage, precache allowlist/credentials, auth/API/private/query/cross-origin exclusion, all writes and Authorization exclusion, offline route index, no runtime cache writes and version invalidation/development worker. Only synthetic Bearer strings used. Ordinary assertion errors exit nonzero; no real credentials/provider/backend.

**scripts/Serve-MobileShell.mjs**, invoke node scripts/Serve-MobileShell.mjs:
- async function serve(request: IncomingMessage,response: ServerResponse): Promise<void> — GET/HEAD only; fixed realpath artifacts/task0301/publish/wwwroot; canonical boundary/realpath check, reject backslash/NUL/outside/reserved API/auth routes, fixed MIME extensions and32MiB per-file limit; known or other extensionless UI routes→index for NotFound; other missing files404; bad paths400, unsupported methods405, safe catch404. Reads public files only; no directory listing/uploads/backend.
- Top-level host:127.0.0.1:5181, request/headers timeout10000ms, no-cache/nosniff/referrer-policy/denied camera+mic+geolocation; SIGINT/SIGTERM closes its own server. No CORS/HTTPS/public listener; development utility only, not a production host.

**scripts/Verify-MobileBrowser.mjs**, invoke node scripts/Verify-MobileBrowser.mjs [--published]:
- async function until(check,label,timeout=45000): Promise<void> — bounded condition polling100ms; timeout throws.
- function call(method,params={},session=sessionId): Promise<object> — fixed CDP test operations on newly spawned isolated Chrome; per-call20s timeout.
- async function evaluate(expression): Promise<unknown> — fixed authored DOM/test expressions; exception details are not dumped.
- async function navigate(route): Promise<void> — fixed local route, waits actual Blazor shell/h1.
- async function viewport(width,height,mobile): Promise<void> — explicit emulated dimensions/orientation only; no physical-device claim.
- async function screenshot(name): Promise<void> — published-only real viewport pixels to docs/images/task0301/*.png; no owner profile/data; no image generation/editing.
- async function verifyPortraits(count = 1): Promise<void> — scripts/Verify-MobileBrowser.mjs; waits up to45s for the exact number of actual images to decode at1086x1448, then asserts contain fitting, nonzero box, no CSS filter/transform and full opacity. Calls until/evaluate/assert, returns completion or throws a bounded timeout/assertion failure. DOM only, no asset edits/credentials/backend request or new process; caller's test lifetime owns cancellation. Used for Home(1) and selection/Settings(2), both online and offline. Example: await verifyPortraits(2). This verifies static framing only, not physical-phone color accuracy, GPU performance or animation.
- function verified(message): void — sanitized assertion-group output/evidence list.
- Entry arguments only --published; constants development5180/published5181; fresh artifacts/task0301/browser-profiles/isolated-* profile, repo-local TEMP/TMP, child env only SystemRoot/TEMP/TMP; trusted installed fixed Chrome path, headless/read-only UI checks, no --no-sandbox/security bypass. No Gemini/Codex generation.
- Tests actual styled startup/branding, nine screens/not-found, keyboard skip link, selection/reload/three-value storage/corruption, disabled login/chat/mic, portrait/landscape overflow, mic above nav, manifest, local-only request destinations/zero unhandled exceptions and console errors (Log domain); published mode adds real worker control/cache/offline reload and settings route.
- Browser normal reload with network cache disabled is used; a hard reload intentionally bypasses service workers in Chrome and is not the offline test. Browser.close addresses only the new profile's CDP target; no owner Cloud/Agent/browser is terminated. Diagnostic catch emits only this public shell's short DOM and generic exception count; screenshot on failure is historical and not acceptance evidence. Results JSON in ignored artifacts; errors nonzero. No durable profile cleanup promise or phone certification.

## xUnit test/helper catalog

tests/Lumos.Tests/MobileFoundationTests.cs: public sealed class MobileFoundationTests. Exact public signatures:

- public void PreferencesRoundTrip(AvatarChoice avatar, DisplayLanguage language, bool reducedMotion) —6 cases, exact closed schema/readback.
- public void CorruptedPreferencesRecover(string? json) —16 malformed/ambiguous schema cases.
- public void OversizeAndInvalidEnumsAreRejected() — oversize/default and invalid write enums.
- public Task SelectionSwitchesPersistsAndNotifies() — one-time initialization, notification and actual two-way selection/reload.
- public Task CorruptedStorageRecovers() — defaults without deleting unrelated data.
- public Task UnavailableStorageUsesTabMemory(bool throws) —2 cases, false/JSException paths.
- public Task PreferenceCancellationPropagates() — pre-cancelled gate, zero JS calls/readiness.
- public Task PreferenceUpdatesAreSerialized() —20 concurrent valid updates, persisted/current equality.
- public void ApprovedAssetPathsAndImportFlagsAgree(AvatarChoice avatar, string path) —2 cases, exact allowlist/import flag/file presence/unknown enum.
- public void ApprovedPortraitBytesArePreserved(string filename, string expectedSha256) — tests/Lumos.Tests/MobileFoundationTests.cs;2 fixed-data cases. Reads each supplied PNG, asserts PNG signature,1086x1448 dimensions and original SHA256 from AVATAR_ASSET_SPEC. Inputs are fixed owner-approved filenames/hash baseline, output is assertion completion. Depends on source checkout/BCL binary primitives/SHA256; read-only effect, missing/unreadable files or mismatches fail. No credentials/network/cancellation/deadline because local bounded synchronous test reads; no image modification. Example theory data: lumos-avatar-male.png and its documented original hash. Protects appearance/aspect ratio at the file boundary alongside actual-browser contain checks.
- public void ManifestAndBrandingAreConsistent() — manifest/root theme/icon dimensions/hash and byte-identical mobile copy.
- public void RequiredRouteExists(string page, string route) —9 explicit routes.
- public void BrowserSourceCannotAccessBackendSecretsOrTools() — production-source allowlist boundaries, disabled controls/no login inputs/image fallback.

Private helpers string Root() searches source checkout above test assembly; string Read(string path) reads fixed Mobile source; sealed PreferenceBrowser : IJSRuntime implements ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) and InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args), with synthetic Stored/Available/Throws/Reads/Writes; checks cancellation, only fixed identifiers, JSException simulation; no real storage or network. Bounded synchronous fake interop, local fixture failures only. Source checkout required. ProjectStructureTests.ProjectReferencesRespectLayerBoundaries(string,string[]) adds Mobile with zero edges, preserves existing test/backend edges. Total new xUnit cases43 including that architecture row; original320 retained.

## Known limitations

Actual human PNG import is complete; no rig/GLB/animation/voice/auth/API integration. Future interop signatures are proposals only. No secret scanner can prove absence of all unknown secrets; reviewed closed code/assets plus bundle inventory/pattern/hash checks supply evidence without reading real environment credentials. Current filesystem/installed runtime/security gaps and physical-device acceptance remain open. See MOBILE_SECURITY, AVATAR_ENGINE, AVATAR_ASSET_SPEC and final DEV_LOG evidence.
