# Workspace security — Task 02.04

The future intended source entry is ID lumos, label LUMOS Personal AI, path F:\My\cd\cd.LUMOS. It is **not approved/configured for runtime review**. Defaults contain no workspaces. Only locally reviewed synthetic Git fixtures without secrets are eligible. API/model inputs contain workspace IDs, never filesystem paths.

Registry snapshots definitions and checks approved+synthetic flags, safe ID/label, canonical existing local root and exact HTTPS Git origin without credentials/query/fragment. .git must be a directory; linked worktrees unsupported. Reject traversal/relative/UNC/device/alternate-stream/network paths, root/ancestor reparse points, and every descendant reparse point before recursion. Tree capped512 entries, metadata bounded8192 bytes. Actual Windows junction/descendant rejection is tested.

Workspace .codex/.agents/AGENTS.md/SKILL.md, common secret filenames/extensions and Git hooks are refused. Git alternates/commondir/gitdir/config.worktree are refused. .git/config accepts only explicit core metadata and exact origin/fetch metadata; includes/hooksPath/filters/fsmonitor/SSH/pager and unexpected execution settings refused. Validation invokes no Git/network command and repeats before execution.

Eligibility checks do not establish confidentiality. Filename inspection cannot prove harmless file contents; owner review required. Paths/hash checks have TOCTOU limits. Same-user profile/registry and unrelated files may remain readable. Read-only is not a confinement guarantee.

## Effective-source audit and unresolved gates

No Codex authentication material or user-config values were extracted. The following records what is checked and what remains unverified, rather than claiming an effective configuration audit succeeded.

| Surface | Implemented / unresolved |
|---|---|
| Installation | Native path/hash/version/help checks; CLI0.179.0 observed, runtime path unset by default |
| Workspace | Synthetic/review flags, path/tree/Git restrictions; actual source not enabled |
| User configuration | --ignore-user-config supported; other effective layers not thereby disabled |
| Project/ancestor/global instructions and skills | Common fixture surfaces rejected; complete effective instruction loading unverified |
| Rules and managed policy | No ignore-rules/trust/bypass; actual managed/system/user/project constraints unreviewed and never overridden |
| MCP/plugins/hooks | No remote/model registration; effective managed/system/default extensions unverified |
| Authentication | No auth file read/copy or login/logout; supported ChatGPT auth under isolated OS identity unverified |
| Environment | Cleared except SystemRoot; does not prevent OS-level profile/registry reads |
| Sandbox/network | Candidate read-only/no-escalation/no remote/search flags; actual confidentiality and extension egress unverified |
| Process tree | Own handle/bounded cleanup/quarantine; complete OS containment/termination proof unimplemented |

Official [Windows guidance](https://learn.chatgpt.com/docs/windows/windows-sandbox) distinguishes implementation/platform limits. The [security cookbook](https://learn.chatgpt.com/docs/enterprise/security-cookbook) requires complementary OS access controls and effective tests. See CODEX_INTEGRATION for official source/capability observations.

Production policy denies every generation, independently of Owner approval/configuration/model/script flags. Physical child cannot attest complete tree termination either. A separately reviewed implementation must establish all these gates:

- [ ] OS-enforced read isolation across tools/subprocesses/profile/registry.
- [ ] Negative tests with harmless outside-workspace sentinels, never real secrets.
- [ ] Effective write/network/extension and inherited-data controls.
- [ ] Reviewed managed/system/user/project rules, hooks, MCP, plugins, skills and instructions.
- [ ] Supported authentication without copying owner auth or unrelated profile access.
- [ ] Confirmed containment and complete owned-tree termination.
- [ ] Informed owner acceptance before actual source review.
- [ ] Explicit owner live verification of one approved synthetic task.

Mocks cannot close these gates. No sandbox setup, account/ACL changes, installation/update/login or live generation occurred. Only repository-local owned test fixtures were created/cleaned. Do not weaken organization restrictions to make the integration run.
