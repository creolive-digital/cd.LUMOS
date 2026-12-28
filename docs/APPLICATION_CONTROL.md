# Application control

Application control exposes L2 capability IDs for listing, launching, closing, and querying the status of registered applications. No arbitrary process launch is possible.

## ApplicationRegistry

Loaded from `config/applications.json` at Agent startup. Implements `IApplicationRegistry` (not separately defined; accessed via `ApplicationCapability`). Reload requires Agent restart.

### ApplicationDescriptor fields

| Field | Type | Description |
|---|---|---|
| `Id` | string | Stable application identifier (e.g., `notepad`). Case-insensitive lookup. |
| `DisplayName` | string | Human-readable name shown in the UI. |
| `ExecutablePaths` | string[] | Ordered list of candidate executable paths. The first path that exists on disk at resolution time is used. |
| `SupportedOperations` | string[] | Which of `launch`, `close`, `status` are permitted for this application. |
| `LaunchPermissionLevel` | CapabilityPermissionLevel | Minimum permission level required to launch. Currently always L2. |
| `ClosePermissionLevel` | CapabilityPermissionLevel | Minimum permission level required to close. Currently always L2. |
| `ApprovedArgTemplates` | string[] | Exact argument strings or templates that may be passed at launch. Only these strings are accepted; arbitrary arguments are rejected. Empty list = no arguments permitted. |

### Executable path resolution

`ApplicationRegistry.ResolveExecutable(appId)` iterates `ExecutablePaths` in order and returns the first path where `File.Exists` is true. Returns `null` if no path exists. If `null`, `apps.launch` returns `CapabilityErrorCode.HardwareUnavailable`.

## Capability IDs

| CapabilityId | Operation | Level |
|---|---|---|
| `apps.list` | Returns all registered application descriptors | L2 |
| `apps.launch` | Launches application by ID with optional pre-approved arguments | L2 |
| `apps.close` | Closes all processes matching the application's known executables | L2 |
| `apps.status` | Returns `isRunning: bool` for the application | L2 |

## Arguments

`apps.launch` accepts an optional `args` key in the Arguments dictionary. The value must exactly match one of the `ApprovedArgTemplates` for the application, or be absent (which is accepted when no arguments are needed). Any other value is rejected with `InvalidArguments`.

## Example `config/applications.json`

```json
{
  "applications": [
    {
      "id": "notepad",
      "displayName": "Notepad",
      "executablePaths": [
        "C:\\Windows\\system32\\notepad.exe",
        "C:\\Windows\\notepad.exe"
      ],
      "supportedOperations": ["launch", "close", "status"],
      "launchPermissionLevel": "L2Controlled",
      "closePermissionLevel": "L2Controlled",
      "approvedArgTemplates": []
    }
  ]
}
```

## Security constraints

- Only registry-listed applications may be launched.
- Only pre-approved argument templates may be passed.
- `ApplicationRegistry` is read-only after startup; it cannot be modified through any API.
- The registry file is loaded from a path configured at startup; it is not user-supplied.
- `apps.launch` resolves the executable path at execution time, not at startup, to handle cases where the application is installed after Agent startup.
