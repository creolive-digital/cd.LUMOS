# Memory API contracts

All endpoints require BrowserOwner authentication (session cookie `lumos-session`). Mutation endpoints require the `X-XSRF-Token` antiforgery header. Endpoints return `404 Not Found` when persistence is not configured.

---

## Profile endpoints

### GET /api/browser/profile

Returns the owner profile. If no profile row exists, returns a default profile.

**Auth**: BrowserOwner session cookie  
**Antiforgery**: not required  
**Response 200**:

```json
{
  "id": "guid",
  "displayName": "Owner",
  "preferredLanguage": "en",
  "responseStyle": "conversational",
  "memoryEnabled": true,
  "conversationRetentionDays": 365,
  "preferredAvatar": null,
  "preferredVoice": null,
  "timeZoneId": null,
  "explicitPreferences": null,
  "updatedAtUtc": "2026-12-28T00:00:00+00:00"
}
```

**Errors**: `401 Unauthorized` (unauthenticated), `404 Not Found` (persistence not configured).

---

### PUT /api/browser/profile

Updates one or more profile fields. All fields are optional; omitted fields are not modified.

**Auth**: BrowserOwner session cookie  
**Antiforgery**: required (`X-XSRF-Token`)  
**Request body**:

```json
{
  "displayName": "My Name",
  "preferredLanguage": "si",
  "responseStyle": "formal",
  "memoryEnabled": false,
  "conversationRetentionDays": 180,
  "preferredAvatar": "female",
  "preferredVoice": "Puck",
  "timeZoneId": "Asia/Colombo",
  "explicitPreferences": "Respond in Sinhala when asked."
}
```

**Response 200**: updated profile object (same schema as GET).  
**Errors**: `401 Unauthorized`, `403 Forbidden` (antiforgery failure), `404 Not Found`.

---

## Memory endpoints

### GET /api/browser/memory

Lists confirmed memory records with optional pagination and filtering.

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Query parameters**:

| Parameter | Type | Default | Description |
|---|---|---|---|
| `offset` | int | 0 | Skip N records |
| `limit` | int | 20 | Maximum records returned (max 500) |
| `category` | string | — | Filter by category |
| `confirmed` | bool | — | Filter by IsOwnerConfirmed |

**Response 200**:

```json
{
  "items": [
    {
      "id": "guid",
      "category": "fact",
      "content": "Owner prefers dark mode.",
      "sourceType": "explicit",
      "confidenceScore": 1.0,
      "isOwnerConfirmed": true,
      "retentionPolicy": "permanent",
      "createdAtUtc": "2026-12-28T10:00:00+00:00",
      "updatedAtUtc": "2026-12-28T10:00:00+00:00"
    }
  ],
  "totalCount": 1,
  "offset": 0,
  "limit": 20
}
```

---

### POST /api/browser/memory

Creates a new memory record. Owner-created records are confirmed immediately.

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Request body**:

```json
{
  "category": "preference",
  "content": "Owner prefers TypeScript over JavaScript.",
  "retentionPolicy": "permanent"
}
```

`retentionPolicy` defaults to `"permanent"` if omitted.

**Response 201**: the created record (same schema as list item).  
**Errors**: `400 Bad Request` (missing category or content), `401`, `403`, `404`.

---

### GET /api/browser/memory/{id}

Returns a single memory record.

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Response 200**: single record object.  
**Errors**: `401`, `404` (not found or deleted).

---

### PUT /api/browser/memory/{id}

Updates content and/or category of a memory record.

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Request body**:

```json
{
  "content": "Updated content.",
  "category": "fact"
}
```

Both fields are optional; omit a field to leave it unchanged.

**Response 200**: updated record.  
**Errors**: `401`, `403`, `404`.

---

### DELETE /api/browser/memory/{id}

Hard-deletes a memory record and its embedding (cascade).

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Response 204 No Content**.  
**Errors**: `401`, `403`, `404`.

---

### GET /api/browser/memory/suggestions

Returns pending AI suggestions (unconfirmed, non-deleted records).

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Response 200**: array of record objects (same schema as list item).

---

### POST /api/browser/memory/suggestions/{id}/confirm

Confirms an AI suggestion, making it active for retrieval.

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Response 200**: the confirmed record.  
**Errors**: `401`, `403`, `404`, `409 Conflict` (already confirmed or deleted).

---

### DELETE /api/browser/memory/suggestions/{id}/reject

Rejects an AI suggestion (soft-deletes it).

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Response 204 No Content**.  
**Errors**: `401`, `403`, `404`.

---

### GET /api/browser/memory/search

Keyword search over confirmed, non-deleted memory records.

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Query parameters**:

| Parameter | Type | Description |
|---|---|---|
| `q` | string | Search term (required) |
| `limit` | int | Maximum results, default 10 |

**Response 200**: array of record objects.  
**Errors**: `400 Bad Request` (empty q), `401`, `404`.

---

### GET /api/browser/memory/export

Exports all confirmed, non-deleted records as CSV.

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Response 200**: `text/csv` file with columns `id,category,content,sourceType,createdAtUtc,updatedAtUtc`.  
**Errors**: `401`, `404`.

---

### GET /api/browser/memory/count

Returns the count of confirmed, non-deleted records.

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Response 200**:

```json
{ "count": 42 }
```

---

## History endpoints

### GET /api/browser/history

Lists persistent conversations ordered by most recently updated.

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Query parameters**: `offset` (int, default 0), `limit` (int, default 20).  
**Response 200**:

```json
{
  "items": [
    {
      "id": "guid",
      "title": "My first conversation",
      "messageCount": 4,
      "createdAtUtc": "2026-12-28T10:00:00+00:00",
      "updatedAtUtc": "2026-12-28T11:00:00+00:00"
    }
  ],
  "totalCount": 1,
  "offset": 0,
  "limit": 20
}
```

---

### POST /api/browser/history

Creates a new persistent conversation record.

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Request body**: `{ "title": "Conversation title" }`  
**Response 201**: conversation object.

---

### GET /api/browser/history/{id}

Returns a single conversation.

**Auth**: BrowserOwner  
**Response 200**: conversation object.  
**Errors**: `401`, `404`.

---

### PUT /api/browser/history/{id}

Renames a conversation.

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Request body**: `{ "title": "New title" }`  
**Response 200**: updated conversation object.  
**Errors**: `401`, `403`, `404`.

---

### DELETE /api/browser/history/{id}

Deletes a conversation and all its messages (cascade).

**Auth**: BrowserOwner  
**Antiforgery**: required  
**Response 204 No Content**.  
**Errors**: `401`, `403`, `404`.

---

### GET /api/browser/history/{id}/messages

Returns messages for a conversation ordered by `CreatedAtUtc` ascending.

**Auth**: BrowserOwner  
**Antiforgery**: not required  
**Response 200**: array of message objects:

```json
[
  { "id": "guid", "role": "user", "content": "Hello", "createdAtUtc": "..." },
  { "id": "guid", "role": "assistant", "content": "Hi", "createdAtUtc": "..." }
]
```

---

### GET /api/browser/history/count

Returns total conversation count.

**Auth**: BrowserOwner  
**Response 200**: `{ "count": 5 }`.
