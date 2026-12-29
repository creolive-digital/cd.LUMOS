# Release Versioning — LUMOS

## Scheme

LUMOS uses **stable semantic versioning**: `vMAJOR.MINOR.PATCH`

| Segment | Increments when |
|---|---|
| MAJOR | Breaking protocol or config changes requiring manual owner action |
| MINOR | New capabilities, features, or non-breaking API additions |
| PATCH | Bug fixes, security patches, documentation |

Pre-release tags (`v1.0.0-beta`, `v1.0.0-rc.1`) are **not deployed** — the GitHub Actions workflow only triggers on `^v\d+\.\d+\.\d+$`.

## Tag creation

Tags are always created by the owner from a commit already on `main`:

```bash
# Verify you're on main and clean
git checkout main
git status           # must be clean
git pull origin main

# Tag and push
git tag v7.1.0 -m "Phase 07.1: description"
git push origin v7.1.0
```

The workflow validates that the tagged commit is reachable from `origin/main` before deploying.

## Phase to version mapping

| Phase | Versions |
|---|---|
| Phase 01 — Foundation | v1.x.x |
| Phase 02 — AI/Gemini | v2.x.x |
| Phase 03 — Voice/Avatar | v3.x.x |
| Phase 04 — Persistence | v4.x.x |
| Phase 05 — PC Control | v5.x.x |
| Phase 06 — Production Infrastructure | v6.x.x |
| Phase 07 — Deployment | v7.x.x |

## Versioned release directories

Each deployment creates `/opt/lumos/releases/VERSION/` on the VPS. The `/opt/lumos/current` symlink points to the active release.

```
/opt/lumos/
├── releases/
│   ├── 7.0.0/          ← older release (kept for rollback)
│   └── 7.1.0/          ← active release
└── current -> releases/7.1.0/
```

The deploy-helper.sh prunes releases older than the two most recent.

## Release manifest

Each build produces `release-manifest.json` embedded in the archive:

```json
{
  "version": "7.1.0",
  "tag": "v7.1.0",
  "commit": "<sha>",
  "builtAt": "2026-12-29T12:00:00Z",
  "dotnetRid": "linux-x64",
  "agentRid": "win-x64"
}
```

This file is verified by deploy-helper.sh before activation.

## Windows Agent versioning

The Windows Agent is published as `lumos-agent-VERSION-win-x64.zip` and attached to the GitHub Release. The owner downloads and deploys the Agent manually — the CI/CD pipeline does not push to Windows machines.

## Hotfix procedure

For urgent security fixes that cannot wait for the next planned release:

```bash
git checkout main
git pull
# Apply fix commits
git add <files>
git commit -m "fix: security patch description"
git tag v7.0.1
git push origin main v7.0.1
```

Hotfixes increment PATCH. Never skip a version number to signal urgency — the deployment pipeline does not distinguish.
