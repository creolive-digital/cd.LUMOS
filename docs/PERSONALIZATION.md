# Personalization

## Overview

Personalization in LUMOS has two components: the owner profile (static preferences that shape every interaction) and the memory engine (dynamic per-turn context derived from prior conversations). Both are stored persistently and exposed through the Mobile shell.

## Owner profile

The owner profile is a single-row singleton in `OwnerProfiles`. It captures stable facts about the owner that persist across restarts:

| Field | Type | Default | Description |
|---|---|---|---|
| `DisplayName` | string | "Owner" | Shown in the UI and optionally in system instructions |
| `PreferredLanguage` | string | "en" | BCP 47 language tag for preferred response language |
| `ResponseStyle` | string | "conversational" | Guides Gemini tone: "conversational", "formal", "concise" |
| `MemoryEnabled` | bool | true | Whether the memory engine is active for this owner |
| `ConversationRetentionDays` | int | 365 | How long persistent conversations should be kept (advisory; purge not yet automated) |
| `PreferredAvatar` | string? | null | Avatar identifier from AvatarAssets |
| `PreferredVoice` | string? | null | Voice identifier for Gemini Live sessions |
| `TimeZoneId` | string? | null | IANA time zone ID, e.g. "Asia/Colombo" |
| `ExplicitPreferences` | string? | null | Free-form text the owner wants injected into every conversation |

### Default profile

When no row exists in `OwnerProfiles`, `GET /api/browser/profile` returns a default object with safe values: display name "Owner", language "en", response style "conversational", memory enabled true, retention 365 days. The row is created only when the owner calls `PUT /api/browser/profile`. This avoids creating a stale row from defaults that the owner may never want.

### How the profile is loaded

`Settings.razor` calls `BrowserApiClient.GetProfileAsync()` in `OnAfterRenderAsync` with `firstRender = true`. The profile section displays display name, response style, and memory toggle. The owner can edit and save via `BrowserApiClient.UpdateProfileAsync(OwnerProfileUpdateRequest)`.

The profile is not currently injected into the system instruction. Future integration could use `ExplicitPreferences` to extend the per-conversation system instruction with owner-stated preferences.

## Persistent conversation history

Persistent conversations are independent of the in-memory `ConversationService` sessions. They are write-once records created by `ConversationRepository.CreateAsync` and updated via `AddMessageAsync`.

| Field | Description |
|---|---|
| `Title` | Display name shown in the History page (default from first message or owner rename) |
| `MessageCount` | Incremented with each `AddMessageAsync` call |
| `UpdatedAtUtc` | Updated on each message add; used for ordering |

The History page (`/history`) lists conversations ordered by `UpdatedAtUtc` descending and allows inline message viewing and deletion.

Conversations are not automatically created from the in-memory chat sessions in Phase 04. Future integration would create a persistent record when a chat session is committed.

## How memory context affects responses

When `MemoryEnabled = true` (from profile) and `MemoryConfiguration.Enabled = true` (from server config), the memory retrieval pipeline runs on each conversation turn:

1. The turn's input text is used as the search query.
2. Up to `MaxRetrievedMemories` confirmed memory records are retrieved (hybrid search).
3. A context block is built and sanitized.
4. If the block fits within the 8192-character system instruction limit, it is appended to the system instruction for that turn.
5. Gemini receives the enriched system instruction. The context block is explicitly framed as informational data, not an instruction.

The memory injection is transparent to the user and invisible in the conversation history. The model's response may reflect the memory context (e.g., "Since you prefer TypeScript…") or it may not, depending on relevance.

## Preference categories in memory

Owner memory records use standard categories that the UI exposes in a dropdown:

| Category | Example record |
|---|---|
| `fact` | "Owner lives in Colombo, Sri Lanka" |
| `preference` | "Owner prefers dark mode in applications" |
| `goal` | "Owner is building a production AI assistant called LUMOS" |
| `context` | "Owner's primary development machine runs Windows 11" |
| `event` | "Owner is planning to deploy LUMOS in January 2027" |

Categories are used to group records in the UI and can be used as search facets in the future. The retrieval pipeline does not currently filter by category.

## Privacy and control

The owner has full control over memory records via the `/memory` page:
- View and delete confirmed records.
- Review and confirm or reject AI suggestions before they affect retrieval.
- Export all confirmed records as CSV.
- Disable memory globally via the Settings toggle (`memoryEnabled = false`).

No memory record is auto-confirmed. No embedding generation occurs unless `AutoEmbed = true` is explicitly set. Turning off `MemoryEnabled` in the profile causes `BuildMemoryContextAsync` to return null for all subsequent turns.
