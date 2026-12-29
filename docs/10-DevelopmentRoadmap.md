# 10 · Thirty-day development roadmap

The 30-day clock starts after design approval. One developer owns each slice. Run locally, capture evidence and stop for owner review at each phase exit. Use the buffer for the mandatory demo first. A scheduled date does not authorize work.

**Current gate.** The owner manually tested and approved Phase 7, committed it as `60450b0` and pushed it to GitHub. The [Phase 7 evidence](codex-evidence/phase-07-realtime-notifications.md) records the implementation candidate before owner acceptance. The [Phase 8 candidate](codex-evidence/phase-08-observability-deployment.md) covers the authorized days 21–24. Native Edge and the local distributed trace passed. Docker runtime validation is pending on an available engine. Stop for owner review before committing Phase 8 or starting Phase 9.

## Approved MVP · Phases 1–10

| Phase | Deliverable | Days | Evidence or review gate |
| --- | --- | --- | --- |
| 1 | Planning and architecture | 1–3 | [Scope](12-MVP-Scope.md) and [architecture decisions](11-ArchitectureDecisions.md) |
| 2 | Project foundation | 1–3 | [Foundation](codex-evidence/phase-02-foundation.md) |
| 3 | Identity and authentication | 4–7 | [Identity](codex-evidence/phase-03-identity.md) |
| 4 | Business and service catalog | 4–7 | [Catalog, checklist and two-business Edge demo](codex-evidence/phase-04-business.md) |
| 5 | Booking and check-in | 8–12 | [Booking and walk-in intake](codex-evidence/phase-05-intake.md). Phase 6 completes staff confirmation of booked arrivals. |
| 6 | Queue management | 13–16 | [Visit transitions, FIFO dispatch, estimates and HTTP board](codex-evidence/phase-06-queue.md) |
| 7 | RabbitMQ, notifications and SignalR | 17–20 | [Durable delivery, recovery and live refresh](codex-evidence/phase-07-realtime-notifications.md). Owner accepted and pushed. |
| 8 | Customer UX, observability and deployment | 21–24 | [Customer and staff journey, recovery, telemetry and deployment](codex-evidence/phase-08-observability-deployment.md). Native checks passed. Compose configuration validated. Container startup remains unverified. |
| 9 | Performance, security and regression testing | 25–27 | Await separate owner approval. Measure acceptance criteria and investigate failures. |
| 10 | Final MVP validation and documentation | 28–30 | Await separate owner approval. Reproduce the local demo and deliver verified evidence and limitations. |

## Original schedule and exit demonstrations

The first two work windows each cover two phases. Keep the existing dependencies, day ranges and exit demonstrations. Apply [engineering and validation rules](../AGENTS.md) throughout. Use synthetic fixtures and record reproducible environment details without machine-specific paths or secrets.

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

## Proposed extensions · Phases 11–16

These proposals are outside the approved MVP and its 30-day schedule. **Each requires separate, explicit owner approval before implementation.** Finishing Phase 10, approving another extension or having spare time grants no authorization. The ₹0 budget and local demonstration requirement apply to every proposal.

| Proposed phase | Extension | Decision needed before implementation |
| --- | --- | --- |
| 11 | Multi-branch and location management | Define branch access within each business, calendars and data isolation. |
| 12 | Multiple customer bookings and service-specific queues | Agree on capacity, open-visit limits and FIFO fairness before changing any booking or dispatch invariant. |
| 13 | .NET MAUI customer mobile application | Confirm Android and iOS targets, MVVM and the local Android APK walkthrough using existing gateway APIs. |
| 14 | Nearby business discovery, maps and navigation | Agree on location consent, business visibility, attribution and a permitted zero-cost map source. |
| 15 | AI recommendations and smart queue predictions | Approve tenant-scoped inputs and local model resources. Label estimates and advice, preserve deterministic fallbacks and keep decisions in Queue. |
| 16 | QR code check-in and mobile push notifications | Review replay protection, staff presence confirmation, notification consent and zero-cost delivery before selecting libraries. |

The [MVP scope](12-MVP-Scope.md) also describes optional AI and IoT work. Neither is required for the local demo. Keep optional integrations disabled until the owner approves the specific work.
