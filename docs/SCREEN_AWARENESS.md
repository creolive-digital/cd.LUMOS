# Screen awareness

Screen awareness is provided by a single L3 capability: `screen.capture`. It performs an in-memory JPEG capture of a specified display and returns the data as base64. It never writes to disk and never executes automatically.

## ScreenCaptureCapability

Implemented in `src/Lumos.Windows/Screen/ScreenCaptureCapability.cs`.

| Property | Value |
|---|---|
| `CapabilityId` | `screen.capture` |
| `DisplayName` | Screen Capture |
| `Category` | Screen |
| `PermissionLevel` | L3Sensitive |
| `IsAvailable` | `true` on Windows; `false` on non-Windows platforms. |

## Arguments

| Key | Type | Range | Description |
|---|---|---|---|
| `displayIndex` | int | 0–N | Zero-based index of the display to capture. Defaults to 0 (primary display). |
| `maxWidth` | int | 100–2560 | Maximum capture width in pixels. If the display is wider, the image is downscaled proportionally. Defaults to 2560. |
| `quality` | int | 20–95 | JPEG quality. Lower = smaller payload, higher = more detail. Defaults to 70. |

## Response payload

```json
{
  "captured": true,
  "format": "jpeg",
  "imageBase64": "<base64-encoded JPEG>",
  "metadata": {
    "displayIndex": 0,
    "captureWidth": 1920,
    "captureHeight": 1080,
    "originalWidth": 1920,
    "originalHeight": 1080,
    "wasScaled": false,
    "quality": 70,
    "sizeBytes": 189432
  }
}
```

## Secure desktop guard

Before capturing, `ScreenCaptureCapability` checks whether the input desktop is `Winlogon` or `Screen-saver` via `OpenInputDesktop` + `GetUserObjectInformationW`. If the secure desktop is active, the capability throws `CapabilityErrorCode.PolicyDisabled` and no capture is taken. This prevents inadvertent capture of UAC prompts, Windows Hello dialogs, and other credential-entry surfaces.

If the secure desktop check itself fails (e.g., access denied), the guard defaults to `false` (proceeds), since failure likely means the standard user desktop is active.

## Size limit

The JPEG output must not exceed 5 MB (`MaxOutputBytes = 5 * 1024 * 1024`). If the compressed image exceeds this limit after encoding, the capability throws `CapabilityErrorCode.ResultTooLarge`. Reduce `quality` or `maxWidth` to stay within the limit.

## Display enumeration

Display bounds are enumerated via `EnumDisplayMonitors` + `GetMonitorInfo`. If enumeration returns no results (unusual), a 1920×1080 fallback rectangle is used.

## Execution model

The GDI+ capture call is wrapped in `Task.Run` to avoid blocking the Agent's async execution context. The 30-second capability execution timeout still applies.

## Security constraints

- `screen.capture` requires a valid single-use L3 approval token obtained from the Approval Center (`/approvals`) before execution.
- The returned image base64 is in-memory only; `ScreenCaptureCapability` never writes to disk.
- The image must not be automatically forwarded to Gemini or any AI model. Sending a screenshot to an LLM is a separate, explicit owner action with its own disclosure decision.
- There is no recurring or scheduled screen capture. Each capture requires its own approval.
