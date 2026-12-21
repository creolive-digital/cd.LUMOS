# Codex integration — Task02.04

Implemented runtime/approval/workspace/protocol/API infrastructure is detailed in [CODEX_RUNTIME](CODEX_RUNTIME.md), [TASK_APPROVAL](TASK_APPROVAL.md), [WORKSPACE_SECURITY](WORKSPACE_SECURITY.md) and [exact catalog](CODE_REFERENCE_TASK_0204.md). Final complete isolated build0 warnings/errors13.14s;320 tests pass,0 failed/skipped17s. Actual SignalR uses fake Codex only. The planning/evidence below remains preserved; no live generation or actual source review is enabled.

Owner authorizes only read-only review proposals with separate immutable approval. No live generation is automatically run. Baseline: clean main da21365; isolated restore successful, six-project build0 warnings/errors35.88s,245 tests pass9s. Existing owner Cloud/Agent processes were not stopped.

## Security gate and official research

Observed native Codex CLI0.179.0 using only version/help; stdin/noninteractive exec/read-only/json/ephemeral/no-subagents/ignore-user-config supported. The installed native executable is separate from npm .cmd/.ps1 shims. No installation/update/login/logout/doctor/auth reading occurred.

Official references checked2026-12-21:
- [Non-interactive execution](https://learn.chatgpt.com/docs/non-interactive-mode): structured stdin/JSON automation and configuration/trust caveats.
- [CLI flags](https://learn.chatgpt.com/docs/cli/reference): current supported non-generation/help surface.
- [Configuration precedence](https://learn.chatgpt.com/docs/config-file/config-basic): managed/system/user/project layers and plugins.
- [Agent approvals/security](https://learn.chatgpt.com/docs/agent-approvals-security): approval and sandbox boundaries are distinct.
- [Windows sandbox](https://learn.chatgpt.com/docs/windows/windows-sandbox): Windows10 best-effort support and implementation differences.
- [Security cookbook](https://learn.chatgpt.com/docs/enterprise/security-cookbook): combine application settings with external access controls; validate actual effective behavior.

Read-only does not prove workspace-confined reads or protect same-user environment/registry/profile secrets. Clearing child environment cannot remove OS access to the owner's profile. Existing authentication may rely on that profile. Effective managed/user/project configuration, MCP/plugins/hooks/skills/instructions/rules and child process containment have not been independently established as safe. Production isolation policy must deny generation unconditionally in this task; no JSON/env toggle can bypass it. Tests use injected fake runtimes/processes only. Actual repository review is disabled until a separately reviewed isolation design and informed owner acceptance.

## Contract selected before implementation

Keep ping protocol version1 unchanged; add a separate typed Codex protocol version1 with explicit Review operation. Cloud owns bounded in-memory proposal/approval/state and authenticated routes; Agent owns runtime/workspace validation/queue/process adapter. Contracts shared, no circular reference or new package. Owner API uses workspace IDs/device IDs, never CLI/path input. Initial lumos source path is a documented intention, not an approved runtime workspace.

Proposed API family (implementation must keep docs synchronized): GET /api/codex/{deviceId}/availability and /workspaces; POST /api/codex/tasks; GET /api/codex/tasks/{taskId}; POST task /approve, /reject, /cancel; GET task /result. Owner only. Full immutable approved review instructions visible to Owner for review; Gemini gets minimal metadata only and cannot approve/cancel. Long-running work returns immediately, one active process per Agent with bounded queue/records/deadlines and no replay after reconnect.

Existing text/ping tools stay unchanged by default. Additional Codex proposal/status metadata tools require a separate explicit opt-in. No raw Codex output/source/files sent to Gemini. Live owner script has non-generation preflight and separately acknowledged single-task live observation, which refuses while isolation is unverified. It never proposes/approves/replays a task. No Phase03/commit/push/deployment.
