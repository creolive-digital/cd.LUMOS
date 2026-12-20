# Engineering concepts — living learning notes
- SignalR: persistent bidirectional messaging; the PC initiates an outbound connection, so inbound PC ports are not necessary. Reconnection alone does not guarantee delivery.
- Tool calling: AI proposes structured arguments; ordinary application code validates and executes authorized operations. The model is not the security boundary.
- Idempotency: a repeated task ID must not repeat side effects. Durable storage is necessary to preserve deduplication across restarts.
- CancellationToken: cooperative cancellation in .NET; process termination is a separate concern for CLI tools.
- Windows user session: desktop automation must run in the relevant interactive session; a service in Session 0 cannot simply operate the user desktop.
- PWA voice: HTTPS microphone permission and streaming audio; mobile OS background restrictions require real-device testing.
- Persistent queue: store task state independently of a voice session, including retry/expiry and unknown outcome handling.

For each new concept add: definition, reason for use, relevant source symbols, diagram/example, tradeoffs, failure mode and tests or official reference.
