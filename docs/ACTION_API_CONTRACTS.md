# Action API contracts

Browser-authenticated HTTP endpoints for Phase 05 PC Control. All endpoints require `BrowserOwner` authorization (browser session cookie + antiforgery token for mutations). All responses include `Cache-Control: no-store`.

Base URL: `http://127.0.0.1:5140` (loopback only).

---

## Capabilities — `/api/browser/capabilities`

### GET `/api/browser/capabilities?deviceId={id}`

Lists capabilities registered on a device.

**Response 200**
```json
{
  "capabilities": [
    {
      "capabilityId": "screen.capture",
      "displayName": "Screen Capture",
      "category": "Screen",
      "permissionLevel": "L3Sensitive",
      "isAvailable": true,
      "unavailableReason": null
    }
  ],
  "deviceId": "pc-one"
}
```
Returns an empty list if `deviceId` is omitted.

---

### POST `/api/browser/capabilities/submit`

Dispatches a capability to a device. Requires antiforgery token. For L3 capabilities, `approvalToken` must be supplied and is validated and consumed before dispatch.

**Request body**
```json
{
  "capabilityId": "screen.capture",
  "targetDeviceId": "pc-one",
  "arguments": { "displayIndex": "0", "quality": "70" },
  "approvalToken": "<single-use token from approval>"
}
```

**Response 202 Accepted** — dispatched successfully
```json
{
  "requestId": "...",
  "capabilityId": "screen.capture",
  "targetDeviceId": "pc-one",
  "status": "Dispatched",
  "payload": null,
  "errorCode": "None",
  "createdAtUtc": "...",
  "completedAtUtc": null
}
```
`Location` header: `/api/browser/capabilities/executions/{requestId}`

**Response 503** — `AgentOffline` or `PolicyDisabled` (capacity)
**Response 400** — validation error or other `CapabilityErrorCode`
**Response 403** — antiforgery failure or approval validation failure

---

### GET `/api/browser/capabilities/executions`

Returns up to 100 recent in-memory execution snapshots.

**Response 200**
```json
{ "executions": [ { "requestId": "...", "status": "Succeeded", "payload": "{...}", ... } ] }
```

---

### GET `/api/browser/capabilities/executions/{requestId}`

Polls a specific execution. Browser should poll until `status` is a terminal value: `Succeeded`, `Failed`, or `Expired`.

**Response 200** — execution snapshot (same shape as above)
**Response 404** — unknown request ID

---

## Approvals — `/api/browser/approvals`

### GET `/api/browser/approvals`

Lists pending approvals awaiting an owner decision.

**Response 200**
```json
{
  "approvals": [
    {
      "id": "...",
      "capabilityId": "screen.capture",
      "targetDeviceId": "pc-one",
      "description": "Capture display 0 for the owner dashboard",
      "status": "Pending",
      "isConsumed": false,
      "requestedAtUtc": "...",
      "expiresAtUtc": "...",
      "decidedAtUtc": null
    }
  ]
}
```

---

### GET `/api/browser/approvals/recent?limit=50`

Returns recent approvals (all statuses) up to `limit` (1–200).

---

### GET `/api/browser/approvals/{id}`

Returns a single approval by ID.

---

### POST `/api/browser/approvals`

Creates a pending approval request. Requires antiforgery token.

**Request body**
```json
{
  "capabilityId": "screen.capture",
  "targetDeviceId": "pc-one",
  "description": "Capture the primary display",
  "arguments": { "displayIndex": "0" },
  "resourceIdentifier": null,
  "operationName": "capture"
}
```

Validation: `capabilityId` ≤ 128 chars; `description` 1–500 chars; `targetDeviceId` required.

**Response 201 Created**
```json
{ "approvalId": "...", "status": "Pending" }
```

---

### POST `/api/browser/approvals/{id}/approve`

Owner approves a pending request. Requires antiforgery token. Returns the raw single-use token exactly once.

**Response 200**
```json
{ "approvalId": "...", "approvalToken": "<base64 token>" }
```

**Response 409** — approval not found, already decided, or expired.

---

### POST `/api/browser/approvals/{id}/deny`

Owner denies a pending request. Requires antiforgery token.

**Response 204** — denied
**Response 409** — cannot deny (not pending)

---

## Scheduler — `/api/browser/scheduler`

### GET `/api/browser/scheduler/tasks?active={bool}`

Lists scheduled tasks. Filter by `active` (optional).

### POST `/api/browser/scheduler/tasks`

Creates a scheduled task. Required fields: `title`, `capabilityId`, `targetDeviceId`. `maxRetries` clamped 0–5.

### GET `/api/browser/scheduler/tasks/{id}`
### PUT `/api/browser/scheduler/tasks/{id}` (patch — only supplied fields updated)
### DELETE `/api/browser/scheduler/tasks/{id}` (soft delete → 204)

---

### GET `/api/browser/scheduler/reminders?active={bool}`

Lists reminders. Filter by `active` (optional).

### POST `/api/browser/scheduler/reminders`

Creates a reminder. Required: `title`, `fireAtUtc`.

### GET `/api/browser/scheduler/reminders/{id}`
### PUT `/api/browser/scheduler/reminders/{id}` (patch)
### DELETE `/api/browser/scheduler/reminders/{id}` (soft delete → 204)

---

## Workflows — `/api/browser/workflows`

### GET `/api/browser/workflows?active={bool}`

Lists workflow definitions.

### POST `/api/browser/workflows`

Creates a workflow definition. Required: `name` (≤ 200 chars). `maxDurationSeconds` clamped 10–3600.

### GET `/api/browser/workflows/{id}`
### PUT `/api/browser/workflows/{id}` (patch — `name`, `description`, `stepsJson`, `isActive`)
### DELETE `/api/browser/workflows/{id}` (soft delete → 204)

### GET `/api/browser/workflows/{id}/executions`

Lists executions for a definition (last 50).

### GET `/api/browser/workflows/executions/{execId}`

Returns a single execution by ID.

---

## Common error shape

All error responses use the RFC 7807 problem detail format:

```json
{ "type": "...", "title": "InvalidArguments", "status": 400, "traceId": "..." }
```
