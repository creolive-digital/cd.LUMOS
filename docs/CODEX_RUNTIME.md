# Codex runtime — Task 02.04

**Real generation is disabled.** Production UnverifiedCodexIsolationPolicy always returns IsolationUnverified; no setting or approval overrides it. CLI flags were observed, but confidentiality, effective configuration/authentication and complete process-tree containment remain unverified. Tests inject fake runners/children/policy. No authenticated Codex generation occurred.

## Layers and lifetimes

Six projects/reference graph unchanged: Agent→Contracts, Brain→Contracts, Cloud→Brain+Contracts. No package added. Cloud owns singleton CodexTaskCoordinator and Owner APIs; it never starts Codex. Agent owns ICodexRuntime/CodexRuntimeManager, workspace validation and ICodexProcessRunner. Additive Codex protocol1 leaves ping protocol1 unchanged.

```mermaid
flowchart LR
    Owner[Authenticated Owner] --> API[Loopback Owner API]
    Gemini[Opted-in Gemini] --> Proposal[Cloud proposal only]
    API --> Approval[Exact immutable single-use approval]
    Proposal --> Store[Bounded task store]
    Approval --> Store
    Store -->|Typed SignalR| Agent[Assigned authenticated Agent]
    Agent --> Queue[Bounded queue and retained IDs]
    Queue --> Workspace[Revalidate synthetic allowlist]
    Workspace --> Gate{Effective isolation verified}
    Gate -->|Production no| Deny[Failed IsolationUnverified]
    Gate -->|Fake tests only| Runner[Process boundary]
    Runner --> Evidence[Exit and bounded JSONL validation]
    Evidence -->|Correlated metadata| Store
```

Approval HTTP returns without awaiting full review. Agent has one active run, default4 waiting/128 retained IDs (configurable1–8 waiting,1–256 records). Cloud defaults128 tasks,120-second decision window,600-second absolute expiry. Review duration10–300 seconds/default120, shortened by remaining expiry and cancellation. Metadata/dispatch waits5 seconds; reports2 seconds; capability cache30 seconds with one active probe and excess probes refused. No lock spans network awaits.

Queued evidence is published before runtime execution via Ready synchronization. Queue cancellation prevents start; active cancellation waits bounded cleanup before uncertainty. An uncertain run quarantines the runtime: no potentially overlapping second process. Reconnect sends cached states only; Cloud restart loses task ownership/state and rejects unknown reports. No replay or durable recovery.

## Fixed candidate process plan

Only locally reviewed canonical native .exe plus expected SHA256 is accepted, never PATH/model/HTTP names or shell shims. Ancestor/reparse/network/hash/MZ checks precede probes/launch. Hash proves a pinned file, not publisher trust or absence of path races. Only --version/exec --help probes can run in production; known version currently exactly0.179.0 and required help flags are checked.

The entire candidate plan was parsed with appended --help, generating no request:

```text
<reviewed native exe> --no-daemon --ask-for-approval never exec --ignore-user-config --no-subagents --sandbox read-only --json --ephemeral --color never --cd <approved canonical workspace> -
```

ProcessStartInfo uses ArgumentList, no shell, hidden window, redirected streams. Bounded instruction goes only to stdin with fixed read-only/output guidance. No arbitrary flags or command task exists. never forbids interactive escalation; it does not bypass sandbox restrictions. A managed policy that disallows this mode must fail, with no fallback.

Excluded: --trust, --ignore-rules, remote/cloud/search/add-dir/worktree/resume/fork, output-file/automatic-review/dangerous bypass flags. --ignore-user-config does not settle other effective configuration. Organization restrictions are not modified.

Child environment is cleared; only SystemRoot restored. No inherited Gemini/LUMOS/OpenAI/proxy secrets, PATH, APPDATA, USERPROFILE or CODEX_HOME. LUMOS reads/copies no Codex auth files. Same-user profile/registry access remains possible and supported authentication compatibility unverified, so generation remains denied.

## Owned process lifecycle

```mermaid
flowchart TD
    V[Validate approval workspace expiry] --> G{Isolation gate}
    G -->|Denied| D[No process]
    G -->|Test permit| P[Pin exe and fixed arguments]
    P --> S[Start own child handle]
    S --> IO[Bounded stdout stderr and exit wait]
    IO -->|Complete exit0 tree proof| OK[Numeric result]
    IO -->|Fault deadline cancellation or no tree proof| K[Cancel IO and terminate own child tree]
    K --> C{All owned descendants confirmed stopped}
    C -->|Yes| F[Failed Cancelled or TimedOut]
    C -->|No| U[Uncertain and quarantine]
```

Only the Process returned by Start can be terminated; no external PID lookup/kill. Parent exit and Kill(entireProcessTree:true) cannot attest all descendants stopped. Physical Child therefore returns TreeCompletionConfirmed=false/termination unconfirmed. A verified OS containment adapter is not implemented. Fake children explicitly test both outcomes. Existing owner processes were not stopped.

Streams cap65536 characters each, JSONL line16384, events128, final JSON4096. Output faults trigger cleanup immediately. Parser requires ordered thread/turn/completion, unique root/item fields and known events. Thoughts/commands/source/raw errors are discarded; file-change events cannot succeed. Partial/malformed/oversized/nonzero output fails. Success requires exit0, tree proof, completed turn and exact final {"findingCount":0..1000}.

Owner result contains only ExitCode/FindingCount/EventCount. Detailed findings/raw text/source are intentionally withheld in this initial integration; numeric success proves process/protocol completion, not semantic review quality. Gemini never receives this result or full approved request.

## Configuration

Agent copies config/codex.runtime.json; LUMOS_CODEX_CONFIG can select an owner-reviewed local nonsecret file. Defaults have executable/hash=null and workspaces=[]. No runtime reload, remote configuration or enable-live flag. Strict loader rejects unknown/unsafe fields; optional loader falls back to an empty disabled capability so ping remains available. Cancellation propagates.

| Property | Default / bounds |
|---|---|
| executablePath / executableSha256 | null/null; absolute canonical native .exe /64 hexadecimal digest, reviewed locally |
| queueCapacity |4;1–8 waiting, one active fixed |
| recordCapacity |128;1–256 and≥queue, retained IDs not evicted/reused |
| workspaces |[];≤8 unique definitions |
| workspace.id / displayName |safe ID1–64 / nonsecret label1–64 without controls |
| workspace.path / expectedOrigin |existing canonical local Git root / exact credential-free HTTPS origin |
| workspace.approved / synthetic |false/false; both required for discovery eligibility, never generation authorization |

See WORKSPACE_SECURITY, TASK_APPROVAL and CODE_REFERENCE_TASK_0204.
