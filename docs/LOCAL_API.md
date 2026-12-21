# Task 02 local API contract — implemented and locally verified

Current Task02.02 adds seven Owner-only conversation/provider-monitoring routes documented in [CONVERSATION_ENGINE.md](CONVERSATION_ENGINE.md) and [CODE_REFERENCE_TASK_0202.md](CODE_REFERENCE_TASK_0202.md). Existing ping HTTP/hub contracts below remain unchanged. Conversation bodies alone allow64 KiB; task HTTP/hub remain8192 bytes. All10 saved unauthorized HTTP requests passed; new xUnit cases verify authorized conversations against fake Gemini HTTP. No model/tool dispatch bridge.


All listeners: IPv4 loopback only. Owner and devices use distinct canonical Base64 encodings of 32 random bytes in the Authorization: Bearer header. Tokens are never accepted through query strings. Only owner credentials can access the three HTTP routes; only device credentials can connect to /agentHub. Device IDs derive from server credential configuration, not result bodies. JSON is camelCase; enum values are strings; unknown request properties are rejected. No endpoint accepts executable instructions.

| Route | Input | Successful output | Rejections |
|---|---|---|---|
| GET /api/agents | Owner header | 200 AgentConnectionInfo[] (deviceId, protocolVersion, connectedAtUtc) | 401/403 |
| POST /api/tasks | Owner header, TaskRequest JSON | 202 TaskSnapshot, Location /api/tasks/{id} | 400 invalid/unsupported, 409 duplicate, 410 expired, 503 offline/capacity/send failure |
| GET /api/tasks/{taskId:guid} | Owner header, GUID | 200 TaskSnapshot, lazy expiry applied | 401/403/404 |

TaskRequest: taskId (nonempty GUID), protocolVersion (1), targetDeviceId (1–64 ASCII letters/digits/._-), tool (system.ping), createdAtUtc (UTC offset zero), expiresAtUtc (UTC offset zero, after creation, at most five minutes after creation). Creation may be at most five seconds in the future. Expired requests are rejected. TaskResult: taskId, protocolVersion, status, output (pong for success; null for failure), errorCode (None for success; safe enum for failure), completedAtUtc (UTC). No free-form error text or reporting-device field.

TaskSnapshot: request, status, result (nullable). Store is bounded, process-local and thread-safe; task IDs are never reused within a Cloud process. Registry holds one current connection per authenticated device. Submission checks online presence and reserves the task before network dispatch. Presence does not prove receipt: acknowledgment separately changes Dispatched to Running. Device-only methods GetConnectionInfo(), Acknowledge(Guid), ReportResult(TaskResult) enforce current connection, assignment, expiry and state. Same terminal result is accepted idempotently; conflicting terminal results are rejected. Disconnect does not prove execution failure. Reconnection flushes cached results without automatic task replay.

Errors are `{ "code": "SafeEnumValue" }` for application errors; framework binding/auth/routing rejections may have empty bodies. Missing/invalid credentials fail startup before listening. Invalid JSON never enters dispatch. Result errors returned by hub methods are enums, never raw exceptions. HTTP is permitted solely for isolated local development; TLS and production identity are required before remote use. In-memory state and deduplication do not survive restarts.
