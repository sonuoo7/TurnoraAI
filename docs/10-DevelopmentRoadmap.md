# 10 · Thirty-day development roadmap

The clock below starts after design approval. One developer owns each slice. Run locally and capture evidence at each exit. Optional work can use contingency only after the mandatory demo passes.

Phase 3 delivered Identity. Phase 4 completes the days 4–7 milestone with Business persistence, owner offering creation, tenant sign-in in React, and catalog and checklist screens. Phase 5 begins the days 8–12 booking and intake slice.

The Phase 4 exit demonstration passed on the native stack, including two-tenant Edge verification and responsive screen review. The owner approved days 8–12. Phase 5 delivers calendar and intake. The owner approved days 13–16 for Phase 6. Queue transitions, estimates and the HTTP board are recorded in the [Phase 6 evidence](codex-evidence/phase-06-queue.md). Days 17–20 were authorized for [Phase 7 delivery and live refresh](codex-evidence/phase-07-realtime-notifications.md). Stop for owner review before days 21–24. [Phase 4 evidence](codex-evidence/phase-04-business.md)

| Days | Work and dependency | Exit demonstration |
| --- | --- | --- |
| 1–3 | Confirm product assumptions. Pin compatible .NET 9, EF Core and Ocelot versions. Spike gateway routes, JWT validation, SignalR negotiation/upgrades and SQLite contention. | Browser connects through gateway; two independent writers preserve the counter guard. Record exact versions and machine. |
| 4–7 | Build Identity and Business, tenant-scoped login, operator/customer fixtures, catalog and checklist screens. Establish private volumes and migrations. | Two businesses sign in. Customer sees only own catalog. Owner creates offering. |
| 8–12 | Implement calendar, booking and walk-in intake, snapshots, receipts, history and transactional outbox writes. | Competing bookings have one winner. Retry after lost response returns original result. |
| 13–16 | Implement check-in sequence, dispatch, transitions, estimates and operator board. | Two operators contend safely. Show a customer moving from booking through completion. |
| 17–20 | Connect RabbitMQ, publisher confirms, inbox, retries, parking queue, notifications, hub and browser refresh. | Stop and restart broker; recover durable notices and show reconnect behavior. |
| 21–24 | Complete customer UX, error paths, readiness, structured logs, OTLP tracing and local Compose startup. | Demonstrate one continuous trace and full customer/operator journey on a clean start. |
| 25–27 | Run isolation, concurrency, restore, browser and performance suites. Fix core failures. | Record measured results for F1–F9 and Q1–Q6. Triage gaps by effect on demo. |
| 28–30 | Buffer, reproduce clean demo, finalize walkthrough and curate Codex evidence. | One repeatable scripted demo, verified results and clearly stated limitations ready for owner review. |

If gateway integration or transactional correctness slips, use the buffer first. Keep seeded setup, a single counter and in-app notifications. Defer optional profiles, visual polish and alternate vertical demos. Escalate a mandatory scope change to the owner if the revised schedule still misses day 30. Submission or publication requires a separate owner decision.
