# Database schema

All tables are created by EF Core 10 from `LumosDbContext.OnModelCreating`. Column types shown are the EF Core model types; SQLite stores `DateTimeOffset` as `INTEGER` (Unix ms) due to the value converter (see DATABASE_ARCHITECTURE.md).

## OwnerProfiles

Single-row singleton. At most one row exists at any time; `UpsertAsync` replaces the row on each update.

| Column | Type | Constraints |
|---|---|---|
| `Id` | `Guid` | PK |
| `DisplayName` | `string` | Required, max 100 |
| `PreferredLanguage` | `string` | Required, max 20, default "en" |
| `ResponseStyle` | `string` | Required, max 50, default "conversational" |
| `MemoryEnabled` | `bool` | Required |
| `ConversationRetentionDays` | `int` | Required |
| `PreferredAvatar` | `string?` | Max 50 |
| `PreferredVoice` | `string?` | Max 50 |
| `TimeZoneId` | `string?` | Max 100 |
| `ExplicitPreferences` | `string?` | Max 4096 |
| `CreatedAtUtc` | `DateTimeOffset` | Required |
| `UpdatedAtUtc` | `DateTimeOffset` | Required |

No indexes beyond PK. The singleton contract is enforced in `OwnerProfileRepository.GetAsync` (returns the first row) and `UpsertAsync` (replaces by id or inserts if absent).

## Conversations

Persistent conversation sessions, independent of the in-memory `ConversationService` sessions.

| Column | Type | Constraints |
|---|---|---|
| `Id` | `Guid` | PK |
| `Title` | `string` | Required, max 200 |
| `MessageCount` | `int` | Required |
| `CreatedAtUtc` | `DateTimeOffset` | Required |
| `UpdatedAtUtc` | `DateTimeOffset` | Required |

**Relationships**: one-to-many with `ConversationMessages` (cascade delete), one-to-many with `MemoryRecords.SourceConversationId` (set null on delete).

## ConversationMessages

Individual messages within a persistent conversation.

| Column | Type | Constraints |
|---|---|---|
| `Id` | `Guid` | PK |
| `ConversationId` | `Guid` | FK → Conversations.Id (cascade delete) |
| `Role` | `string` | Required, max 20 ("user" or "assistant") |
| `Content` | `string` | Required, max 32000 |
| `CreatedAtUtc` | `DateTimeOffset` | Required |

**Indexes**: composite on `(ConversationId, CreatedAtUtc)` for efficient message listing.

## MemoryRecords

Long-term memory records. Only confirmed, non-deleted records are included in retrieval.

| Column | Type | Constraints |
|---|---|---|
| `Id` | `Guid` | PK |
| `Category` | `string` | Required, max 50 |
| `Content` | `string` | Required, max 8192 |
| `SourceType` | `string` | Required, max 50 ("explicit" or "ai_suggestion") |
| `ConfidenceScore` | `float` | Required (1.0 for explicit, 0–1 for suggestions) |
| `IsOwnerConfirmed` | `bool` | Required |
| `IsDeleted` | `bool` | Required |
| `DeletedAtUtc` | `DateTimeOffset?` | Nullable |
| `RetentionPolicy` | `string` | Required, max 50 |
| `SourceConversationId` | `Guid?` | FK → Conversations.Id (set null on delete) |
| `CreatedAtUtc` | `DateTimeOffset` | Required |
| `UpdatedAtUtc` | `DateTimeOffset` | Required |

**Indexes**: on `IsDeleted`, `IsOwnerConfirmed`, `Category`.

**Relationships**: one-to-one with `MemoryEmbeddings` (cascade delete), one-to-many with `MemoryAuditLogs` (cascade delete), optional many-to-one with `Conversations`.

## MemoryEmbeddings

Vector embeddings for memory records. One embedding per record (one-to-one).

| Column | Type | Constraints |
|---|---|---|
| `Id` | `Guid` | PK |
| `MemoryRecordId` | `Guid` | FK → MemoryRecords.Id (cascade delete, unique) |
| `ModelName` | `string` | Required, max 100 |
| `Dimensions` | `int` | Required |
| `VectorBlob` | `byte[]` | Required; little-endian IEEE 754 float32 array |
| `CreatedAtUtc` | `DateTimeOffset` | Required |

`VectorBlob` is `Dimensions × 4` bytes. For SQL Server 2025, vector search uses `CAST(VectorBlob AS VECTOR(768))`.

## MemoryAuditLogs

Lightweight audit trail for memory record lifecycle events.

| Column | Type | Constraints |
|---|---|---|
| `Id` | `Guid` | PK |
| `MemoryRecordId` | `Guid` | FK → MemoryRecords.Id (cascade delete) |
| `Action` | `string` | Required, max 50 ("created", "updated", "deleted", "confirmed", "rejected") |
| `ActorType` | `string` | Required, max 50 ("owner" or "system") |
| `Timestamp` | `DateTimeOffset` | Required |

**Indexes**: on `MemoryRecordId`, on `Timestamp`.

Actor type "system" is used when `SourceType == "ai_suggestion"` creates a record. All owner-initiated actions use "owner". Audit logs are hard-deleted when their parent `MemoryRecord` is deleted (cascade).

## ActionApprovals

Single-use action approval tokens for L3 capability execution. `TokenHash` is null while pending; set only on owner approval.

| Column | Type | Constraints |
|---|---|---|
| `Id` | `Guid` | PK |
| `TokenHash` | `string?` | Max 128; unique (non-null only); SHA-256 hex of the raw token |
| `CapabilityId` | `string` | Required, max 128 |
| `TargetDeviceId` | `string` | Required, max 64 |
| `ArgumentsHash` | `string` | Required, max 128; SHA-256 hex of sorted argument key=value pairs |
| `ResourceIdentifier` | `string` | Required, max 256 |
| `OperationName` | `string` | Required, max 128 |
| `Description` | `string` | Required, max 512 |
| `Status` | `ApprovalStatus` | Required; `Pending`, `Approved`, `Denied`, `Expired`, `Consumed` |
| `IsConsumed` | `bool` | Required; set by `ConsumeAsync` atomically |
| `RequestedAtUtc` | `DateTimeOffset` | Required |
| `ExpiresAtUtc` | `DateTimeOffset` | Required |
| `DecidedAtUtc` | `DateTimeOffset?` | Nullable; set when owner approves or denies |
| `ConsumedAtUtc` | `DateTimeOffset?` | Nullable; set when token is consumed |
| `RequesterSessionIdHash` | `string?` | Max 128; SHA-256 hex of the browser session ID; `null` for non-session-bound approvals *(Phase 06)* |
| `RequestCorrelationId` | `string?` | Max 128; optional caller-supplied correlation ID *(Phase 06)* |

**Indexes**:
- Unique on `TokenHash` (non-null values only). SQLite UNIQUE index treats NULLs as distinct; multiple NULL values allowed.
- Non-unique on `RequesterSessionIdHash` (Phase 06, for query performance).

**Session binding (Phase 06)**: when `RequesterSessionIdHash` is non-null, `ActionApprovalCoordinator.ValidateAndConsumeAsync` enforces that the same browser session that requested the approval must also consume it. This prevents cross-session token theft and post-logout token use. Comparison uses `CryptographicOperations.FixedTimeEquals`.

## Notes on schema evolution

For SQLite development instances, `EnsureCreated` is used; schema changes require dropping and recreating the database. For SQL Server 2025 production, EF Core migrations are applied. If `AutoMigrate = true` and the schema is ahead of the migration history, `Migrate` will fail — this is intentional; run migrations manually or use `AutoMigrate = false` for DBA-managed environments.
