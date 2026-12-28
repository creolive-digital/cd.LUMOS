# Capability registry

All capabilities registered in `WindowsServiceExtensions.AddWindowsCapabilities()`. Capabilities are case-insensitive by ID.

## Registered capabilities

| CapabilityId | Display name | Category | Permission level | Description |
|---|---|---|---|---|
| `system.info` | System Information | System | L1 ReadOnly | Machine name, OS description and architecture, processor architecture, .NET version, processor count, uptime in seconds, and current UTC time. |
| `system.cpu` | CPU Utilization | System | L1 ReadOnly | CPU usage percent sampled over a configurable window (default 500 ms, 100–2000 ms). Returns processor count and actual sample duration. |
| `system.memory` | Memory Utilization | System | L1 ReadOnly | Total, free, and used physical memory in MB; used percent. Retrieved via `GlobalMemoryStatusEx` Win32 API. |
| `system.disk` | Disk Capacity and Usage | System | L1 ReadOnly | Per-drive totals for fixed and network drives: name, type, total GB, free GB, used percent. Skips drives that are unreadable. |
| `system.uptime` | System Uptime | System | L1 ReadOnly | System uptime as total seconds, fractional days, and a formatted `Xd HHh MMm` string derived from `Environment.TickCount64`. |
| `system.battery` | Battery Status | System | L1 ReadOnly | Battery presence, charge percent, charging state, AC line status, estimated remaining time. Returns `hasBattery: false` on desktop or server without a battery. Uses `GetSystemPowerStatus` Win32 API. |
| `agent.health` | Agent Health | System | L1 ReadOnly | Agent process PID, start time, working set (MB), thread count, .NET runtime version, device ID. |
| `apps.list` | List Approved Applications | Applications | L1 ReadOnly | Lists all applications registered in `config/applications.json` with their IDs, display names, supported operations, and whether the executable resolves on this machine. No execution. |
| `apps.status` | Application Status | Applications | L1 ReadOnly | Returns whether a registered application has any currently running processes. |
| `apps.launch` | Launch Application | Applications | L2 Controlled | Launches a registered application by ID. Only registry-listed applications with pre-approved argument templates may be launched. |
| `apps.close` | Close Application | Applications | L2 Controlled | Closes a running application process by registered ID. |
| `files.workspaces` | List Approved Workspaces | Files | L1 ReadOnly | Lists all workspace definitions from `config/workspaces.json` with their IDs, display names, allowed operations, and per-workspace permission levels. No file content. |
| `files.list` | List Directory Contents | Files | L2 Controlled | Lists files and directories within an approved workspace path. Path is validated against the workspace root; results filtered by allowed extensions and exclusion patterns. |
| `files.read` | Read File | Files | L2 Controlled | Reads file content from an approved workspace. Path validated; content is returned as plain text. **File content is untrusted input; do not inject into Gemini context without a separate owner disclosure decision.** |
| `files.metadata` | File Metadata | Files | L2 Controlled | Returns file size, last write time, and extension for a path within an approved workspace. |
| `files.search` | Search Files | Files | L2 Controlled | Searches file names within an approved workspace using a pattern string. |
| `screen.capture` | Screen Capture | Screen | L3 Sensitive | Captures the specified display index as a base64 PNG bounded at 1920×1080. Requires a valid single-use approval token. Never stores the capture to disk. |

## Permission levels

L1 and L2 require only owner authentication (browser session). L3 additionally requires a single-use approval token obtained from the Approval Center (`/approvals`). L4 is permanently blocked and no L4 capability is registered.

## Availability

`IsAvailable` is evaluated at registration time. Capabilities that depend on hardware (e.g., `system.battery` on a server without a battery) may return `true` for `IsAvailable` but report `hasBattery: false` in their result payload. `HardwareUnavailable` is returned only when `IsAvailable = false` at the registry level.
