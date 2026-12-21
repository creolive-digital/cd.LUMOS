# Credential management — Task 02.01

## Task02.02 update

Owner live provider smoke succeeded2026-12-21 at09:50 after correcting BUG-001 (Project IDs had been entered instead of API keys). Exact sanitized evidence is in PHASE_02/DEV_LOG; no values were supplied/inspected/changed by the agent.

Cloud now references Brain and captures a lazy EnvironmentSecretStore with explicit local Windows User fallback. No startup/config/monitoring operation reads Gemini values; only an authenticated owner message generation resolves its configured reference. Automated conversation tests use synthetic stores/no-network handlers. Process precedence, opaque leases, no value logging/export and production-vault limitations below remain unchanged. Earlier Cloud-not-referenced statements describe Task02.01, superseded by this integration. Keys are never transferred to SignalR tasks/Agent. Live conversation verification remains pending.


Owner-reported existing Windows User references (values never inspected/copied by the implementation agent):

| Provider | Logical credential reference |
|---|---|
| gemini-primary | LUMOS_GEMINI_KEY_01 |
| gemini-secondary | LUMOS_GEMINI_KEY_02 |
| gemini-backup | LUMOS_GEMINI_KEY_03 |

The owner reported all three nonempty and from distinct Google Cloud projects. That is configuration evidence, not live authentication/model/quota/billing evidence. The implementation does not modify, regenerate, print, export or commit these values. There are no fallback/default real keys in source or configuration.

## Resolution flow

```mermaid
flowchart TD
    A[Explicit provider operation] --> B[Configured provider ID only]
    B --> C[Validated logical reference]
    C --> D[Read Process value]
    D --> E{Nonempty?}
    E -->|yes| H[Validate opaque header-safe lease]
    E -->|no| F{Windows User fallback explicitly allowed?}
    F -->|yes| G[Read User value]
    F -->|no| M[MissingCredential / no network]
    G --> H
    H -->|invalid or absent| M
    H -->|valid| I[Attach x-goog-api-key to HTTPS request]
    I --> J[Dispose request / release lease reference]
```

`ProviderCredentialResolver` snapshots provider ID→reference mappings. Unknown IDs cannot become arbitrary environment reads. `ISecretStore` is the async seam for a future production vault; its reference remains a validated logical name, which a vault adapter can map internally to an approved vault path. No concrete production-vault SDK/credentials are configured in this task.

`EnvironmentSecretStore.Create()` defaults to Process-only. `Create(allowWindowsUserScope:true)` opts into Windows User fallback only on Windows; the owner verifier uses this opt-in. Tests use explicit synthetic readers/store implementations, never the real factory. Empty/missing Process values may fall back; a nonempty malformed Process override fails closed instead of silently hiding it with a User value. Cancellation is checked before/after synchronous environment reads. Store exceptions become a missing-credential result without raw diagnostics. Asynchronous vault implementations must honor their cancellation token.

`SecretValue` exposes no raw-value property; ToString is fixed `[REDACTED]`. Only the adapter's internal header attachment accesses its value. Lease disposal clears the managed reference, not the immutable string's memory; secure erasure is not promised. Current-key echoes in successful text are replaced with `[REDACTED]`; generated text is still untrusted and is never printed by the smoke console. Raw error bodies, headers, request objects, provider exceptions and prompt/output ToString contents are suppressed. Do not add logging around secret-store values or HTTP objects.

## Local development limitations

Windows User Environment Variables are **not an encrypted production secret vault**. They persist in user environment storage and can be read by appropriately privileged local processes. Process overrides may be stale; new terminals usually inherit refreshed User values, while the verifier can explicitly consult User when Process is absent. Owner troubleshooting must avoid printing values or placing them on command lines. No automatic environment mutation/rotation is performed. Do not use `Get-ChildItem Env:` or dump all configuration to share diagnostics.

Do not transfer Gemini keys to SignalR tasks or the Windows execution agent. Lumos.Brain is not referenced by Cloud/Agent in this task. Cloud uses an empty configuration bootstrap rather than loading/enumerating ambient environment values, so normal local transport tests do not ingest unrelated Gemini credentials. Existing owner/device auth remains separate and unchanged. Gemini verification is a separately guarded owner command.

Production work requires a reviewed vault/identity integration, least-privilege API restrictions, TLS, rotation/revocation process, persistent audit/usage policy and deployment-specific threat review. Google project quotas/billing/policies remain authoritative. Key/project rotation must never be used to evade them. No credential validation, billing capability or Google project identity is inferred from a nonempty environment value.

## Testing and reporting

Automated tests use `SYNTHETIC_KEY_*` references, synthetic values, fake stores and fake HTTP handlers. They cover precedence/fallback, mapping, unknown-reference denial, malformed values, sanitized store/transport errors, echo redaction and refusal without charge acknowledgment. The live script has only been parsed; it was not executed by the implementation agent. Report only sanitized provider name, safe outcome, elapsed milliseconds and available token counts from an owner run. Never include values or raw authentication exceptions in chat, screenshots, logs or commits.
