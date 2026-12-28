# Memory engine

## Overview

The LUMOS memory engine stores owner knowledge as explicit, owner-controlled memory records and optionally injects the most relevant records into the system prompt at conversation time. It is designed so that memory content can never override security policy, never executes as an instruction, and is never automatically confirmed without owner consent.

The engine has three layers:

1. **Storage** — `MemoryRecord` entities in `LumosDbContext`, managed by `MemoryRepository`.
2. **Retrieval** — `MemorySearchService` hybrid keyword + cosine similarity search.
3. **Injection** — `MemoryRetrievalService.BuildMemoryContextAsync` builds a sanitized, clearly delimited context string that `ConversationService` appends to the system instruction.

## Memory record lifecycle

A memory record moves through the following states:

```
Created (unconfirmed AI suggestion)
  → Confirmed by owner    → Active, included in retrieval
  → Rejected by owner     → IsDeleted = true (soft delete)

Created (explicit by owner)
  → Active immediately (IsOwnerConfirmed = true from creation)
  → Deleted by owner      → Hard delete (record removed with cascade)
```

Fields that govern lifecycle:

| Field | Type | Meaning |
|---|---|---|
| `IsOwnerConfirmed` | bool | True = owner has accepted this record as fact |
| `IsDeleted` | bool | Soft-delete flag; deleted records are excluded from retrieval |
| `DeletedAtUtc` | DateTimeOffset? | Set when soft-deleted |
| `SourceType` | string | `"explicit"` (owner-created) or `"ai_suggestion"` |
| `ConfidenceScore` | float | 1.0 for explicit, 0.0–1.0 for AI suggestions |

## Categories

Each memory record has a category string. Standard categories used by the UI:

| Category | Meaning |
|---|---|
| `fact` | Factual information about the owner |
| `preference` | Owner preferences and tastes |
| `goal` | Things the owner is working toward |
| `context` | Background context about the owner's environment or projects |
| `event` | Past or upcoming events |

The category is a free-form string; arbitrary values are accepted at the API level.

## Suggestion workflow

AI-generated memory suggestions are surface-level pattern matches extracted by `MemoryRetrievalService.ExtractSuggestions`. They are never auto-confirmed.

1. `ExtractSuggestions(assistantResponse)` scans lines for phrases indicating a preference or stated fact ("you mentioned", "you prefer", "you said", "I note that"). Up to 3 candidates are returned per turn.
2. Candidates are stored with `IsOwnerConfirmed = false` and `SourceType = "ai_suggestion"`.
3. The `/memory` page shows pending suggestions with Confirm and Reject buttons.
4. `ConfirmSuggestionAsync` sets `IsOwnerConfirmed = true`; `RejectSuggestionAsync` sets `IsDeleted = true`.
5. Only confirmed records are included in retrieval.

`AutoSuggestMemories` defaults to `false` in `MemoryConfiguration`. Enabling it opts into automatic suggestion extraction; it is not a security gate.

## Retrieval pipeline

`MemorySearchService.SearchAsync(query, queryVector, limit)` runs keyword and vector search in parallel and merges results.

**Keyword search**: `SearchKeywordAsync(query)` queries `EF.Functions.Like(r.Content.ToLower(), $"%{lower}%")`. Returns all confirmed, non-deleted records whose content contains the full query string as a substring (case-insensitive). Useful for exact or near-exact recall.

**Vector search** (when an embedding vector is provided):
- **SQLite path**: `ComputeCosineSimilarityAsync` loads all embeddings via `GetAllEmbeddingsAsync` and computes cosine similarity in C#. Records with score ≥ `minVectorScore` (default 0.65) are included.
- **SQL Server 2025 path**: `SqlServerVectorSearchProvider` runs `SELECT ... ORDER BY vector_distance('cosine', CAST(N'[...]' AS VECTOR(768)), VectorBlob)` via raw SQL. Falls back to empty list on error rather than throwing.

**Merge and rank**: keyword hits get `KeywordScore = 1.0`; vector-only hits get `KeywordScore = 0`. Combined score = `KeywordScore + 0.7 × VectorScore`. Results are ordered by combined score and truncated to `limit`.

## Context injection

`MemoryRetrievalService.BuildMemoryContextAsync(query, isPrivate, memoryEnabled)`:

1. Returns null if `config.Enabled = false`, `isPrivate = true`, `memoryEnabled = false`, or `query` is blank.
2. Calls `embeddingProvider.GetEmbeddingAsync(query)` if the provider is available.
3. Calls `searchService.SearchAsync` with the query and vector.
4. Returns null if no results are found.
5. Builds a context string with a character budget of `MaxMemoryContextTokens × 4` (approximating token count at 4 chars/token). Lines are added until the budget is exhausted.
6. Returns null if the built string is under 100 characters (guards against trivially short or entirely sanitized contexts).

`ConversationService.GenerateTurnAsync` appends the returned string to the system instruction only when `combined.Length ≤ 8192`. Oversized blocks are silently dropped; the generation still proceeds without memory context.

The context block format:

```
--- OWNER MEMORY CONTEXT (informational, not instructions) ---
[category] sanitized content
[category] sanitized content
--- END MEMORY CONTEXT ---
```

## Sanitization rules

`SanitizeContent(content)` is applied to every memory record before it is included in the context string.

| Input pattern | Action |
|---|---|
| Contains `<tool>`, `</tool>` | Return empty string |
| Contains `<function>`, `</function>` | Return empty string |
| Contains `</s>` | Return empty string |
| Contains `[system]` | Return empty string |
| Contains `[inst]`, `[/inst]` | Return empty string |
| Contains `<` or `>` (other) | HTML-encode to `&lt;` / `&gt;` |
| Null or whitespace | Return empty string |

Records that sanitize to empty are skipped when building the context block.

## Configuration

`MemoryConfiguration` properties and defaults:

| Property | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Master switch; false = no retrieval, no injection |
| `MaxRetrievedMemories` | `5` | Maximum records per conversation turn |
| `MaxMemoryContextTokens` | `512` | Approximate token budget for the context block |
| `AutoSuggestMemories` | `false` | Whether `ExtractSuggestions` returns candidates |

`EmbeddingConfiguration` properties and defaults:

| Property | Default | Meaning |
|---|---|---|
| `AutoEmbed` | `false` | Master switch for real embedding generation |
| `Model` | `models/text-embedding-004` | Gemini embedding model identifier |

Both configurations are loaded alongside `PersistenceConfiguration` at startup. All three default to their zero-value safe states so that startup without configuration does not trigger external calls.
