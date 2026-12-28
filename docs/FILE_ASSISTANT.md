# File assistant

The file assistant exposes L2 capability IDs for browsing and reading files within owner-defined workspaces. All paths are validated by `PathValidator` before any filesystem access.

## WorkspaceRegistry

Loaded from `config/workspaces.json` at Agent startup. Reload requires Agent restart.

### WorkspaceDescriptor fields

| Field | Type | Description |
|---|---|---|
| `Id` | string | Stable workspace identifier (e.g., `documents`). |
| `DisplayName` | string | Human-readable name shown in the UI. |
| `LocalPath` | string | Absolute path to the workspace root on disk. |
| `AllowedExtensions` | string[] | File extensions permitted for listing and reading (e.g., `.txt`, `.md`). Empty list = all extensions allowed. Case-insensitive. |
| `ExcludedPatterns` | string[] | Glob-style patterns for file names to exclude from results (e.g., `*.tmp`, `~*`). |
| `AllowWrite` | bool | Whether write operations are permitted. Default `false`. Currently no write capability is registered; this field gates future write capability IDs. |

## Capability IDs

| CapabilityId | Operation | Level |
|---|---|---|
| `files.workspaces` | Returns all workspace descriptors | L2 |
| `files.list` | Lists files in a workspace (filtered by extensions and exclusion patterns) | L2 |
| `files.read` | Reads file content from a workspace | L2 |
| `files.metadata` | Returns file size and modification time | L2 |
| `files.search` | Searches file names by pattern within a workspace | L2 |

## Arguments

All file capabilities accept `workspaceId` and `path` (relative) in the Arguments dictionary. `files.search` additionally accepts `pattern`.

## PathValidator pipeline

Before any filesystem operation, `PathValidator.Validate(requestedPath, approvedRoot)` is called. See `docs/WORKSPACE_SECURITY.md` for the full validation sequence. The returned canonical path is used for all subsequent operations.

## Security warning: file content is untrusted input

File content returned by `files.read` is **untrusted input**. It must not be passed to Gemini or any AI model without a separate, explicit owner disclosure decision. File content may contain prompt injection patterns or sensitive data. The file assistant capability never automatically forwards file content to any AI pipeline.

## Example `config/workspaces.json`

```json
{
  "workspaces": [
    {
      "id": "documents",
      "displayName": "Documents/Lumos",
      "localPath": "C:\\Users\\Owner\\Documents\\Lumos",
      "allowedExtensions": [".txt", ".md", ".json", ".csv", ".log"],
      "excludedPatterns": ["*.tmp", "~*", ".git"],
      "allowWrite": false
    }
  ]
}
```
