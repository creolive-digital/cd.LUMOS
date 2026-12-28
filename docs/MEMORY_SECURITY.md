# Memory security

## Credential exclusion

No credential value is ever written to a memory record, persistent conversation message, or audit log. This policy is enforced architecturally:

- API keys are loaded from the secret store (`SecretValue`) and attached to HTTP requests via `SecretValue.Attach(request)`. The raw string is never passed to any persistence method.
- Bearer tokens for owner and device authentication are validated in memory and never persisted anywhere.
- Password hashes (PBKDF2-SHA256) for browser authentication are stored in `browser-auth.json` on the filesystem with restricted permissions, not in the database.
- Raw authentication cookies are never written to the database; session state is in-memory only.
- Provider secrets (Gemini API key, any future secret) are excluded from the credential exclusion list by convention: if it is loaded via `SecretValue`, it must not appear in any `MemoryRecord.Content`, `ConversationMessage.Content`, or any audit log field.

This policy is not enforced by code — it is enforced by architecture. The `MemoryRepository.CreateAsync` and `UpdateAsync` methods accept arbitrary content strings. The contract is that callers (the UI and the Cloud endpoints) must ensure that credential values are never submitted as memory content. The UI provides a free-form text field; the owner is responsible for not entering credential values there.

## Untrusted content

Memory content is treated as untrusted data throughout the pipeline:

- `MemoryRetrievalService.SanitizeContent` is called on every record before it is included in a context string.
- The context block is wrapped in clearly delimited markers so the model can identify it as data, not instructions.
- Memory records cannot trigger code execution, modify system configuration, or change security policy regardless of their content.
- The `SanitizeContent` function never executes content; it is a pure string transformation.

## Sanitization rules

`SanitizeContent(string content)` applies these rules in order:

| Trigger | Action | Rationale |
|---|---|---|
| Contains `<tool>` or `</tool>` | Return `""` | Removes XML-style tool invocation markers |
| Contains `<function>` or `</function>` | Return `""` | Removes function call markers used by some models |
| Contains `</s>` | Return `""` | Removes end-of-sequence token sometimes used in jailbreaks |
| Contains `[system]` | Return `""` | Removes fake system role markers |
| Contains `[inst]` or `[/inst]` | Return `""` | Removes Llama-style instruction delimiters |
| Null or whitespace | Return `""` | Guards against empty injection |
| Contains `<` or `>` (other) | HTML-encode to `&lt;` / `&gt;` | Prevents HTML/XML interpretation |

The check is case-insensitive (`content.ToLowerInvariant()` is compared). If any pattern matches, the entire record is excluded from the context block rather than attempting partial extraction.

Records that sanitize to empty string are silently skipped when building the context block. If all records sanitize to empty, `BuildMemoryContextAsync` returns null and no context is injected.

## AI suggestion gate

AI-generated memory suggestions are always unconfirmed:

- `MemoryRecord.IsOwnerConfirmed = false` on creation when `SourceType = "ai_suggestion"`.
- Unconfirmed records are excluded from retrieval (`SearchKeywordAsync` and vector search both filter on `IsOwnerConfirmed = true`).
- The `/memory` page shows pending suggestions separately from confirmed memories.
- The owner must click Confirm to promote a suggestion to an active record.
- Rejecting a suggestion sets `IsDeleted = true`; the record is excluded from all subsequent queries.
- There is no automatic promotion path; no background process confirms suggestions.

This gate ensures that AI-generated content (which is untrusted) does not influence future responses until the owner has reviewed and accepted it.

## AutoEmbed gate

`EmbeddingConfiguration.AutoEmbed` defaults to `false`. When false:

- `GeminiEmbeddingProvider.IsAvailable` returns false.
- `GetEmbeddingAsync` returns null immediately without making any HTTP request.
- `MemorySearchService.SearchAsync` receives a null vector and runs keyword search only.
- No Gemini embedding calls are made, so no API charges are incurred without owner consent.

Enabling `AutoEmbed` requires the owner to set `EmbeddingConfiguration.AutoEmbed = true` in `config/memory.json` or via `LUMOS_MEMORY_CONFIG`. This is an explicit, deliberate opt-in.

## Codex gate

Task02.04 Codex production execution remains unconditionally disabled. Memory records cannot enable, trigger, or influence Codex execution. The Codex gate is enforced in `CloudApplication.Build` and cannot be overridden at runtime. Memory content classified as `goal` or `context` with Codex-related content has no special status.

## Audit log

Every memory record lifecycle event is logged to `MemoryAuditLog`:

| Action | Trigger | ActorType |
|---|---|---|
| `created` | `CreateAsync` | `"owner"` (explicit) or `"system"` (ai_suggestion) |
| `updated` | `UpdateAsync` | `"owner"` |
| `deleted` | `DeleteAsync` | `"owner"` |
| `confirmed` | `ConfirmSuggestionAsync` | `"owner"` |
| `rejected` | `RejectSuggestionAsync` | `"owner"` |

Audit log entries are stored in `MemoryAuditLogs` with cascade delete from `MemoryRecords`. They are not currently exposed via the API. The audit log is for internal forensic use — it cannot be modified or deleted through any API endpoint.

## Production hardening

- Cloud listeners are IPv4 loopback only (`127.0.0.1`). The persistence layer is not exposed to the network directly.
- The database connection string must not be logged. `PersistenceConfiguration.ConnectionString` should be treated as a low-sensitivity secret and not written to `DEV_LOG.md` or any tracked file.
- SQL Server 2025 connection strings typically contain credentials; use Windows Authentication or managed identity where available on the production VPS.
- SQLite database files should have filesystem permissions that restrict read access to the Cloud process user. `Setup-BrowserAuth.ps1` patterns apply equally to the database directory.
