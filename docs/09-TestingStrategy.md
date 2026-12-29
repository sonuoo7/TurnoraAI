# 09 · Testing strategy

Verify business invariants at the lowest layer that can actually break them. Use a controllable UTC clock and a fresh database per integration test. For locking, filtered indexes, migrations and recovery, use the production EF SQLite provider with real files and independent connections. Use real RabbitMQ for delivery tests. Proposed tools are xUnit, ASP.NET Core test hosting, React Testing Library and Playwright.

| Scenario and requirement | Test level and stimulus | Required observation |
| --- | --- | --- |
| Sign-in and tenant isolation (F1, Q1) | API and hub tests with two tenants, two customers in one tenant, operator and owner | Reject wrong issuer, audience, signature and expiry. Tenant B cannot read or mutate tenant A's visit. Peer customer gets 404. No other business receives hints. |
| Preparation (F2, F7) | API and browser, owner creates offering, customer selects it | Checklist appears before confirmation and persists in the visit snapshot. Non-owner create returns 403. |
| Window race (F3, Q2) | Start independent booking commands for two customers at the same barrier | One 201, one 409, one history row and one event. Cancel and book again successfully before start. |
| Fairness and transitions (F4–F6, F9) | Domain tests for every legal edge, all other state/action pairs, exact start/end and equal check-in times | Only legal changes increment version. The next eligible visit always has minimum sequence. Closing a missed booking permits walk-in. |
| Dispatch contention (F5, Q2) | Two operators dispatch concurrently against at least two waiting rows | One enters service, other receives counter_busy. No eligible customer is skipped. |
| Command retry (Q2) | Lose response after commit, retry with same key, then vary body or expected version | Original result is returned once, changed request conflicts, distinct stale command gets 412. No extra event. |
| Estimates (F7) | Frozen clock, active and waiting visits, overrun, cancellation and empty board | Match the worked example in LLD. Recompute after cancellation. No negative wait. |
| Message faults (F8, Q2, Q4) | Kill publisher after broker confirm, kill consumer after DB commit, reverse two versions, send malformed message, restart broker | One notice per valid event. UI shows current visit. Invalid message is parked, commits survive downtime, backlog drains. |
| Live flow (F8) | Two browser sessions, disconnect customer during completion and reconnect | Inbox recovers completion. Polling recovers lost hints. Operator sees fresh board. |
| Performance and diagnosis (Q3, Q5) | Warm stack, collect timed reads/events and trace one request through RabbitMQ | Publish p95 and sample size alongside hardware; compare with SRS targets. Check readiness and inspect exported data for secret leakage. |
| Repeatable demo (Q6) | Clean local volumes, apply migrations, seed, run browser journey, restart and restore checkpoint | Both tenants isolated, visit history survives restart, core journey works with optional profiles absent. |

## Release evidence

For Phase 4, the native Edge suite captures landing, sign-in, owner, customer, create and detail states at 1440 × 900, 1280 × 800, 768 × 1024 and 390 × 844. It checks horizontal bounds, hit targets, keyboard navigation, field feedback, in-flight actions, success and empty states. Fixture setup generates temporary credentials and captures sign-in before typing. See the [rendered gallery and results](codex-evidence/phase-04-business.md#screen-gallery).

Phase 4 runs Business integration tests against isolated, migrated SQLite files and the actual Identity test server. A Playwright scenario starts Kestrel, Ocelot and Vite and exercises the two-tenant catalog in a browser and over HTTP. [Phase 4 evidence](codex-evidence/phase-04-business.md)

Phase 3 runs real Identity migrations against isolated SQLite files and boots both test hosts. It covers owner registration, tenant and role denials, JWT validation, refresh concurrency, replay, logout, lockout and rate limiting. The [Identity evidence](codex-evidence/phase-03-identity.md) records the automated results and native gateway/restart checks.

Run domain and contract tests on each relevant change. Run real-store integration and browser suites at slice boundaries and on the final candidate. Include JSON examples as contract fixtures. Check required fields, unknown optional fields, stable casing, status, headers and event routing. Test the gateway itself for negotiation and reconnect.

Use a synthetic fixture with two counters in separate businesses, an owner, two operator sessions and at least two customers per business. Freeze the opening interval around the demo clock. Capture actual results, revision, fixture, reproduction steps and known failures in the evidence log. A failing tenant-isolation, scheduling or delivery invariant blocks the core demo. No tests have run in the documentation phase.

Phase 6 exercises the booking-window boundaries, FIFO and per-business tokens, two competing dispatches, receipt replay, stale preconditions, atomic rollback, closed visits and migration of a populated Phase 5 schema. The native Edge scenario uses separate ports and a test-only Queue host to advance the business clock while retaining the original database and real Ocelot and Identity checks. See [Phase 6 evidence](codex-evidence/phase-06-queue.md).

Phase 5 adds calendar boundary and SQLite concurrency tests, injected failure on outbox insertion, and a multi-host Edge scenario for intake. It checks ownership and tenant boundaries, scope-specific permissions, invalid windows, changed-key conflicts, persistence after restart, retry during a Business outage, contention through Ocelot, and responsive customer and staff screens. See [Phase 5 evidence](codex-evidence/phase-05-intake.md).

## Phase 7 test boundaries

Run [the reproduction guide](codex-evidence/phase-07-realtime-notifications.md). The controlled publisher tests lose confirmation and compete for a lease. The SQLite trigger tests fail notice insertion. The conditional RabbitMQ test checks real quorum queues, broker-confirmed routing, retry expiry, negative acknowledgement, redelivery and parking. A missing broker configuration skips that test. The real-time Edge branch also needs disposable broker credentials. Its outage switch is reserved for an external controller of a private test node. The test does not issue broker administration commands.

Acceptance checks include two tenants, two customers in one tenant, a forged business/role selector, invalid origin, a revoked family, anonymous negotiation, protected cursors, operator and customer updates, service restarts and polling during disconnection. Keep timing, agent counts and fixture scope with the evidence. A broker-free browser pass is HTTP regression coverage only.

## Phase 8 operational checks

Use the [Phase 8 evidence](codex-evidence/phase-08-observability-deployment.md) for commands and run boundaries. Keep the browser suite on disposable ports and temporary SQLite files. Verify a missing migration and inaccessible store separately from healthy liveness. Check authentication and an invalid route for a safe problem body, status, cache policy and matching correlation header. Fail an availability read, retry and verify exactly one booking POST. Interrupt Business, Queue, Notification and a disposable broker. Compare readiness with broker health while paused. Verify dispatch, completion, queue refresh and durable inbox recovery.

For an exported trace, follow parent span IDs from Ocelot through dispatch, publication, consumption and SQLite. Confirm telemetry excludes private tags. Check latency, conflicts, oldest age, retries and parked depth independently. Review normal and reduced motion, keyboard actions and redacted screenshots at all four widths. Record Compose rendering separately from image build, container health, persistence across restart and a browser walkthrough on the container stack.
