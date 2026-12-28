# LUMOS — instructions for coding agents
- Read PROJECT_SPEC, ARCHITECTURE, SECURITY, PROGRESS and the active phase before changing code.
- Work on one small acceptance criterion at a time. Report assumptions, changed files, commands, actual test outcomes and unresolved issues.
- Never claim tests passed if they were not run. Never fabricate test results or mark deferred tests as passed.
- For every new or changed public class, method, endpoint, message, configuration or tool, update CODE_REFERENCE with signature, path, purpose, inputs, outputs, side effects, errors, security and test references. Use XML docs for public APIs; explain non-obvious private logic where useful.
- Explain new concepts in CONCEPTS; record architectural changes in DECISIONS; append work to DEV_LOG; update PROGRESS only from evidence. Update RUNBOOK when setup changes.
- Use cancellation tokens for asynchronous I/O; validate external inputs; redact secrets from logs. No secrets in git. Use least privilege and typed allowlisted commands.
- No unrestricted shell, arbitrary remote command, production credentials, destructive action, deployment or git push without explicit owner approval. Do not modify unrelated repositories.
- Before declaring done: build, run relevant tests, inspect diff, update documentation. Ask owner to review phase exit criteria.

## Phase-based development and testing policy (effective 2026-12-28)

The owner has authorized continuous implementation without running the full automated test suite after every subtask within a phase.

**Development rules:**
1. Continue implementation across related subtasks within the current major phase without stopping for subtask acceptance reviews.
2. Do not run the full regression suite after every small implementation change — perform lightweight compilation checks when necessary.
3. Write and maintain automated tests alongside implementation, even when their execution is deferred.
4. Run focused tests when necessary for critical security, authentication, audio processing, data integrity or architectural changes.
5. Run the complete unit, integration, JavaScript and regression test suites at the end of each major phase (Task03.09 for Phase 03).
6. Perform real Gemini API and end-to-end testing at appropriate milestone boundaries with explicit owner authorization.
7. Record untested functionality as "implemented but unverified" — never as passing.
8. Preserve all existing tests and security controls; deferred testing does not authorize unsafe production execution or deployment.
9. Keep unresolved security and environment blockers visible in the documentation (BUG_TRACKER, PROGRESS, PHASE doc).
