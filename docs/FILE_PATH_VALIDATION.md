# File path validation

Path validation and workspace isolation for the Phase 05 file assistant capabilities (`files.*`). Distinct from Codex workspace security (`docs/WORKSPACE_SECURITY.md`), which covers Task 02.04 repository review.

## PathValidator pipeline

`PathValidator.Validate(requestedPath, approvedRoot)` runs eight sequential checks. Any failed check throws `PathValidationException`, which the capability executor maps to `CapabilityErrorCode.InvalidArguments`.

| Step | Check | Rejection reason |
|---|---|---|
| 1 | Empty path guard | `Path must not be empty.` |
| 2 | Absolute path rejection | Rejects rooted paths and UNC paths (`\\`). Only workspace-relative paths are accepted. |
| 3 | Disallowed characters | Rejects `:` (alternate data stream marker) and null bytes (`\0`). |
| 4 | Canonical resolution | `Path.GetFullPath(Path.Combine(approvedRoot, requestedPath))` resolves all `.` and `..` segments. |
| 5 | Root prefix check | Canonical path must start with `approvedRoot + DirectorySeparatorChar`. Prevents traversal to siblings or ancestors of the workspace root. |
| 6 | Reparse point check | Traverses every segment of the canonical path within the workspace root. Any segment with `FileAttributes.ReparsePoint` is rejected. Prevents symlink and junction escapes. |
| 7 | Sensitive root check | Rejects canonical paths that fall under: `%WinDir%`, `%SystemRoot%\System32`, `%SystemRoot%\SysWOW64`, `~/.ssh`, `AppData\Microsoft\Credentials`, `AppData\Microsoft\Protect`. |
| 8 | Return canonical path | Returns the validated canonical absolute path used for all filesystem operations. |

## Extension filtering

`PathValidator.IsExtensionAllowed(filePath, allowedExtensions)` is applied after validation. An empty list allows all extensions. Comparison is case-insensitive.

## Exclusion filtering (glob patterns)

`PathValidator.IsExcluded(fileName, excludedPatterns)` applies per-file-name glob patterns:

| Pattern | Matches |
|---|---|
| `*` | All file names |
| `*.tmp` | File names ending in `.tmp` |
| `~*` | File names starting with `~` |
| `*log*` | File names containing `log` |
| `exact.txt` | Exact name match |

Patterns apply to file names only, not directory names.

## Threat model

| Threat | Mitigation |
|---|---|
| Directory traversal (`../../etc/passwd`) | Steps 4+5: canonical path prefix check. |
| Symlink / junction escape | Step 6: reparse point check on every segment within the workspace. |
| Alternate data stream (Windows) | Step 3: colon rejection. |
| System credential access | Step 7: sensitive root blocklist. |
| Arbitrary file extension disclosure | Per-workspace extension allowlist (step 8 prerequisite). |
| File content used as AI instructions | The file assistant capability never forwards content to Gemini. Sending file content to an AI model is a separate owner disclosure decision. |

## Extension / exclusion interaction

Extension filtering and exclusion filtering are both applied during listing (`files.list`, `files.search`). A file is included in results only if both conditions are satisfied: extension is allowed AND file name does not match any exclusion pattern.

For `files.read` and `files.metadata`, the extension check still applies (a request for a file with a disallowed extension is rejected). The exclusion check is not re-applied at read time (the file must be known to the owner already).

## WorkspaceRegistry

Workspaces are configured in `config/workspaces.json` and loaded at Agent startup. The registry is immutable after startup; config changes require an Agent restart. Each workspace's `LocalPath` is used as `approvedRoot` for all capability calls targeting that workspace. The registry does not validate `LocalPath` at load time.

See `docs/FILE_ASSISTANT.md` for workspace configuration fields.
