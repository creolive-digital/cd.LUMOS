# Data retention

## Memory record retention policies

Each memory record has a `RetentionPolicy` string field that indicates how long the record should be kept. Policy values are advisory in Phase 04; no automated purge runs yet.

| Policy value | Meaning |
|---|---|
| `permanent` | Keep indefinitely |
| `session` | Keep only for the duration of the current session |
| `30days` | Delete after 30 days from `CreatedAtUtc` |
| `90days` | Delete after 90 days from `CreatedAtUtc` |
| `365days` | Delete after 365 days from `CreatedAtUtc` |

The default policy for owner-created records is `permanent`. AI suggestions that are confirmed retain whatever policy was set at creation time (default `permanent`). Rejected suggestions are soft-deleted immediately regardless of retention policy.

Automated purge based on retention policy is not implemented in Phase 04. It is scheduled as future work and will require a background service or scheduled task. Until then, the owner can use the `/memory` page to delete individual records manually or use the bulk delete endpoint (future).

## Conversation retention

`OwnerProfile.ConversationRetentionDays` (default 365) records how long persistent conversations should be kept. This is advisory in Phase 04; no automated purge runs for conversations either.

The owner can delete individual conversations via the `/history` page or the `DELETE /api/browser/history/{id}` endpoint. Message cascade is applied: deleting a conversation deletes all its messages.

## How deletion works

**Memory records (hard delete)**: `MemoryRepository.DeleteAsync` removes the record and its associated `MemoryEmbedding` and `MemoryAuditLog` rows via database cascade. The record cannot be recovered after deletion.

**AI suggestion rejection (soft delete)**: `RejectSuggestionAsync` sets `IsDeleted = true` and `DeletedAtUtc`. The row remains in the database but is excluded from all retrieval queries. Future purge passes can remove soft-deleted records.

**Conversations**: `ConversationRepository.DeleteAsync` removes the conversation; `ConversationMessages` are cascade-deleted. The conversation cannot be recovered.

**OwnerProfile**: there is no delete endpoint for the profile. The profile row persists until the database is dropped or the owner deletes their data at the database level.

## Data export

`GET /api/browser/memory/export` returns a CSV file of all confirmed, non-deleted memory records:

```
id,category,content,sourceType,createdAtUtc,updatedAtUtc
"guid","fact","Owner prefers dark mode.","explicit","2026-12-28T10:00:00+00:00","2026-12-28T10:00:00+00:00"
```

Content fields with commas or quotes are CSV-quoted. The export does not include deleted records, embeddings, or audit logs. There is no equivalent bulk export for conversations in Phase 04.

## What is not retained

The following state is in-memory only and lost on restart:

- In-flight task states (Queued, Dispatched, Running)
- In-memory `ConversationService` sessions (the conversation history shown in the Chat page is in-memory, not automatically persisted to `Conversations`)
- SignalR connection state and agent registrations
- Pre-auth tokens and antiforgery seed state
- Provider circuit breaker state and usage counters

Persistent conversations (`Conversations` table) are only created when explicitly written via `POST /api/browser/history`. The in-memory chat sessions are not automatically persisted.

## Schema evolution and retention

For SQLite (dev), schema changes require dropping and recreating the database. All data is lost. For SQL Server 2025 (prod), EF Core migrations are applied and existing data is preserved.

If a migration drops a column that holds data, EF Core will include that in the migration. Review all generated migrations before applying to production. The `AutoMigrate = false` flag allows a DBA to apply migrations manually and inspect them first.
