# Setup and operations runbook
Phase 01 runs locally only. See PHASE_01 for environment checks. Actual start commands, ports, configuration names and troubleshooting steps must be filled from implemented code, not guessed.

Before VPS deployment: verify OS, TLS/domain, private network, firewall, secret storage, process restart, persistence/backup and rollback. Before mobile voice: verify HTTPS, microphone permission, device compatibility and model access. Before enabling PC tools: verify interactive session, least privilege and stop control.

Incident procedure: stop agent, revoke device credentials, stop queue dispatch, inspect redacted logs, rotate exposed credentials if necessary, and reconcile pending tasks before re-enabling.
