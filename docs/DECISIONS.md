# Architecture decision log
| ID | Decision | Status | Rationale / trade-off |
|---|---|---|---|
| ADR-001 | LUMOS name; second orbital light-beam logo | User approved | Distinct from star logo |
| ADR-002 | Mobile PWA rather than telephone gateway | User approved | No telephony dependency; mobile background limitations |
| ADR-003 | C#/.NET cloud and Windows agent | Proposed | Familiar stack; desktop session constraints |
| ADR-004 | Gemini conversational model + Codex CLI | Proposed | Existing resources; verify API/model/account capabilities |
| ADR-005 | Outbound SignalR; local first | Proposed | Minimize exposed PC surface; requires reliable reconnect logic |
| ADR-006 | Typed allowlisted tools; no arbitrary remote shell | Proposed | Limits blast radius; more integration work |

New ADR: context, alternatives, decision, consequences, status, date and affected files.
