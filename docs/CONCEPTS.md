# Engineering concepts — living learning notes
- SignalR: persistent bidirectional messaging; the PC initiates an outbound connection, so inbound PC ports are not necessary. Reconnection alone does not guarantee delivery.
- Tool calling: AI proposes structured arguments; ordinary application code validates and executes authorized operations. The model is not the security boundary.
- Idempotency: a repeated task ID must not repeat side effects. Durable storage is necessary to preserve deduplication across restarts.
- CancellationToken: cooperative cancellation in .NET; process termination is a separate concern for CLI tools.
- Windows user session: desktop automation must run in the relevant interactive session; a service in Session 0 cannot simply operate the user desktop.
- PWA voice: HTTPS microphone permission and streaming audio; mobile OS background restrictions require real-device testing.
- Persistent queue: store task state independently of a voice session, including retry/expiry and unknown outcome handling.

For each new concept add: definition, reason for use, relevant source symbols, diagram/example, tradeoffs, failure mode and tests or official reference.

## Foundation concepts introduced on 2026-12-20

The concepts above describe future runtime work. The concepts below correspond to the implemented foundation. CODE_REFERENCE supplies exact paths, signatures and configuration values.

| Concept | Definition / reason / source example | Trade-off / failure mode / verification |
|---|---|---|
| SDK versus target framework versus language | SDK builds the code (`global.json`: 10.0.404); `TargetFramework=net10.0` selects runtime APIs; `LangVersion=14.0` selects C# syntax in all `.csproj` files | Installing a runtime alone cannot build; unsupported SDK cannot compile; `dotnet --info`, restore and build verified |
| Exact SDK pin | `rollForward=disable` and `allowPrerelease=false` keep selection at the observed stable SDK | Reproducible compiler choice but each developer must install it; maintenance/security updates need a deliberate pin change; successful build under 10.0.404 |
| SLNX solution / project | `Lumos.slnx` is XML listing four independently built projects and logical folders | No runtime behavior; bad paths prevent solution traversal; `dotnet sln ... list` and full build verify membership |
| Class library / console / Web SDK | Contracts produces a reusable assembly; Agent an executable; Cloud a web host; `.csproj` SDK and output settings select conventions | A process reference does not start the process; framework/runtime availability matters; build all, Agent run verified; Cloud runtime untested |
| Assembly and project reference | `ProjectReference` adds a build dependency and permits using another assembly's types; Cloud→Contracts and Agent→Contracts | Cycles and reverse infrastructure references erode boundaries; four-case `ProjectReferencesRespectLayerBoundaries` checks declared edges; no wire protocol exists merely because projects reference Contracts |
| Nullable reference types | `Nullable=enable` adds compiler analysis and annotations for possible null references | Analysis does not validate runtime data or guarantee safety; null-forgiving `!` in the test follows a path invariant/assertion; build has 0 warnings |
| Implicit/global usings | SDK supplies common imports with `ImplicitUsings=enable`; Tests adds `Using Include="Xunit"` | Less repetitive source but imports are less visible; ambiguous names can need explicit qualification; all source compiles |
| XML documentation | `///` comments document public APIs; `GenerateDocumentationFile=true` emits production assembly XML | Generation does not prove descriptive completeness; no hand-written public production API yet; test fixture carries XML comments and CODE_REFERENCE documents behavior; three production XML outputs observed |
| Top-level statements | Compiler supplies the entry point for the startup statements in each `Program.cs` | Keeps foundation small; compiler-generated Program types are not designed public contracts; Cloud has framework host lifecycle, Agent exits after stdout; build and Agent smoke run verified |
| Web host / binding / host filtering | `CreateBuilder`→`Build`→`Run` hosts ASP.NET Core; `Urls` controls listener addresses; `AllowedHosts` restricts host headers | Neither setting authenticates callers; configuration overrides can change defaults; HTTP loopback is development-only; static configuration/build checked, startup not tested |
| Configuration and launch profile | ASP.NET Core loads settings and trusted local overrides; `launchSettings.json` supplies Development and a URL for local launch | Launch profile does not apply to every hosting mode; base `Urls` supplies default without profile; secrets must stay out of these files; values cataloged, runtime overrides untested |
| NuGet / framework reference / transitive dependency | Tests restores package references and their dependencies; Cloud uses the SDK-provided ASP.NET shared framework without a package reference | Feeds/caches can fail; transitive versions may change without a lock file; resolved inventory captured in CODE_REFERENCE; restore succeeded; no vulnerability audit claimed |
| xUnit theory and assertion | One public test method with four `InlineData` rows becomes four executable cases; assertions fail when the actual reference set differs | Architecture tests cover structure, not application behavior; tests need the checkout under their build directory and read raw XML rather than evaluated MSBuild imports; 4 passed |
| LINQ and XML/path normalization | The test uses `XDocument` and LINQ to select ProjectReference paths, resolves them to absolute paths and sorts with ordinal case-insensitive comparison | Prevents relative spelling/order differences from hiding real edge changes; follows Windows path semantics; malformed metadata fails the test; all four cases verified |
| Ancestor-based repository discovery | `FindRepositoryRoot()` starts at the test assembly directory and walks parents for `Lumos.slnx` | Independent of shell directory; detached test binaries cannot find source and fail clearly; each theory case exercises discovery |
| Restore / build / test separation | Restore resolves dependencies; `build --no-restore` compiles; `test --no-build --no-restore` executes those binaries | Tests can become stale after code changes, so rebuild first; journal records this order and actual results |
| Git ignore and asset evidence | `.gitignore` excludes generated/local files, while SHA-256 compares the branding asset bytes before/after | Ignore rules cannot replace secret/diff review; a matching hash proves byte preservation, not hosting privacy; representative ignore paths verified and logo unchanged |

No new task cancellation or asynchronous application I/O was introduced. Future transport/process code still must follow the cancellation and validation requirements already defined above and in SECURITY.
