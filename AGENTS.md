# LUMOS — instructions for coding agents
- Read PROJECT_SPEC, ARCHITECTURE, SECURITY, PROGRESS and the active phase before changing code.
- Work on one small acceptance criterion at a time. Report assumptions, changed files, commands, actual test outcomes and unresolved issues.
- Never claim tests passed if they were not run. Never advance a phase automatically when acceptance criteria fail.
- For every new or changed public class, method, endpoint, message, configuration or tool, update CODE_REFERENCE with signature, path, purpose, inputs, outputs, side effects, errors, security and test references. Use XML docs for public APIs; explain non-obvious private logic where useful.
- Explain new concepts in CONCEPTS; record architectural changes in DECISIONS; append work to DEV_LOG; update PROGRESS only from evidence. Update RUNBOOK when setup changes.
- Use cancellation tokens for asynchronous I/O; validate external inputs; redact secrets from logs. No secrets in git. Use least privilege and typed allowlisted commands.
- No unrestricted shell, arbitrary remote command, production credentials, destructive action, deployment or git push without explicit owner approval. Do not modify unrelated repositories.
- Before declaring done: build, run relevant tests, inspect diff, update documentation. Ask owner to review phase exit criteria.
