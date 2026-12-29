# 11 · Architecture decision record

ADR-01 through ADR-10 are proposed for owner review. ADR-11 records the owner's approved Phase 2 runtime choice.

| ID | Decision and reason | Cost or revisit trigger |
| --- | --- | --- |
| ADR-01 | Four mandatory deployable services: Identity, Business, Queue and Scheduling (one service), and Notification. Together they cover intake through completion. | Multiple local processes add integration overhead. Keep Intelligence and IoT behind separate optional profiles. |
| ADR-02 | Keep reservations, check-in and dispatch under Queue's write authority. The open-visit and active-counter rules can commit atomically. | A location with many independent resources needs a revised capacity model. |
| ADR-03 | Use EF Core and one private SQLite file per service, local volumes, WAL, bounded writes and one instance per service. Simple machine-local demo and repeatable backups. | Multiple writers contend. Reassess storage before horizontal scaling or multi-host use. |
| ADR-04 | Reserve 30-minute arrival windows; dispatch by committed physical check-in sequence. Customers can understand and verify the rule. | Punctual booking holders can wait behind walk-ins. Guaranteed service appointments require a different scheduling promise. |
| ADR-05 | Take an immutable offering snapshot during intake. Synchronous tenant-authorized lookups keep catalog ownership clear. | New intake depends on Business availability. Existing visits remain serviceable during an outage. |
| ADR-06 | Use local transactions, command receipts, outbox, RabbitMQ confirms and consumer inbox markers. | Delivery is eventual and duplicates are expected. Maintain retry visibility and a replay procedure. |
| ADR-07 | Use durable notices and best-effort SignalR hints. Fetch authoritative data on reconnect and periodically. | Extra reads and short visible lag in exchange for simple recovery. |
| ADR-08 | Authenticate once per business context with short-lived JWTs. Recheck tenant and resource ownership in each service. | Role changes can lag until token expiry. Seeded provisioning fits the demo. |
| ADR-09 | Apply Clean Architecture to Queue; use narrow handlers and adapters in smaller services. | Promote additional domain layers only as rules accumulate. Keep messaging concerns outside aggregates. |
| ADR-10 | Deterministic checklist, dispatch and estimates deliver the core value. Optional local RAG can explain approved preparation notes. | No measured benefit from a model is assumed. Only add inference after core acceptance and a hardware check. |
| ADR-11 | Use .NET 9 throughout the foundation at the owner's request. The installed 9.0.3xx SDK supports the XML solution format. Align ASP.NET Core, EF Core SQLite and Serilog.AspNetCore dependencies to major version 9. | Restore, build and run both test projects on the available SDK. Review runtime support before a production deployment. |

## Phase 3 decisions

- Owner-only registration creates one customer membership in the authenticated business. A globally unique email cannot be attached to a different business through registration. Separate runtime provisioning creates staff memberships.
- Access JWTs use asymmetric signatures and include a session family ID. Identity checks the live family before accepting a protected request. Shared bearer validation keeps other services independent of the Identity database.
- Refresh rotation uses an absolute family lifetime. Concurrent use of the same credential results in one rotation and a family revocation on replay. Clients serialize refresh and recover by signing in.
- Login, registration and session management are local Identity decisions. Their audit effects commit in the same transaction. There is no outbound event contract for Identity in this phase.

## Phase 4 decisions

- Share field labels, inline messages, focus states, icons and typography across six screens using React and local CSS. Use installed system fonts and decorative CSS artwork to keep the demo independent of external assets.
- Keep search, catalog totals and the detail selection in the authenticated workspace. Calculate summaries from tenant-scoped API data. Create requests retain their idempotency key across retries of the same payload. The screen exposes only the fields supported by the service contract.

- Trusted configuration provisions Business profiles with the UUIDs used for Identity membership. The public API cannot select a tenant or create a business on first read.
- Business calls Identity to check the live session before catalog access. This makes logout effective on the next request and adds a bounded dependency on Identity availability. No service reads the other's SQLite file.
- An owner creation command stores its immutable offering and receipt in one transaction. Business emits no integration event under the v1 contract. The internal tenant-scoped detail route supplies the offering for the later intake snapshot.
- The days 4–7 exit demonstration requires browser sign-in and catalog screens. The native demo uses Vite's same-origin proxy and memory-only credentials. Queue work begins after the Phase 4 gate.

A changed decision should record its date, owner, rationale, affected contracts and migration or test implications. Open product questions are recorded in [MVP scope](12-MVP-Scope.md).

## Phase 6 decisions

The existing check-in sequence is both the FIFO ordering key and the customer-visible token within a business. A token persists after closure. Reservations acquire it only when staff confirm physical presence. Use one atomic dispatch command from Waiting to InService. Compute estimates at read time from immutable duration snapshots and the elapsed active-service time. Publish the current observation time with the estimate. The operator board and open customer tracker poll authorized HTTP resources. Messaging integration remains at days 17–20.

## Phase 5 decisions

Use a 09:00–17:00 UTC calendar for the local fixture. A trusted per-tenant configuration may supply another fixed, non-DST zone and daily interval. Begin the seven-date horizon in that zone. Compare UTC instants under the Queue write lock. Staff use an existing customer UUID for intake, verified by Identity. Successful intake receipts live in Queue and replay before repeat directory lookup. The browser retains its command key across same-input retries within the form.

## Phase 7 decisions

**ADR-Phase7 · Confirmed outbox delivery and durable notices.** Queue owns the same SQLite transaction as before. A local database lease and confirmed, mandatory AMQP publication allow recovery without holding a write lock on a network call. Exactly one notice per consumer/event is enforced in Notification's transaction. AMQP delivery is at least once. The native demo uses durable quorum queues on a single RabbitMQ node. This supports restart recovery but provides no replica redundancy.

**ADR-Phase7 · HTTP reconciliation.** The gateway proxies negotiation and WebSockets to one SignalR instance. Clients use the existing serialized access-token rotation, authorized HTTP reads, reconnect and visibility refresh, and a 15-second fallback. A delayed lower visit version cannot roll the board back by applying a hint. The service never accepts a queue command over the hub. Delivery is in-app only.

## Phase 8 decisions

**ADR-Phase8 · Local readiness and separate delivery diagnostics.** Keep liveness cheap. Measure each service's own store and migrations for readiness. Expose AMQP connectivity and pending age independently so an interruption cannot disqualify a working Queue API. Clients continue to read authoritative HTTP state.

**ADR-Phase8 · Optional local telemetry.** Use OpenTelemetry HTTP instrumentation, EF command lifecycle events and explicit messaging spans with the existing outbox parent. An optional HTTP/protobuf exporter feeds a local Collector, Jaeger memory storage and a Prometheus scrape endpoint. Application JSON logs stay on stdout. Trace continuity survives asynchronous work. The viewer has bounded retention and no audit role.

**ADR-Phase8 · Compose overlay.** Retain the standalone broker file and the Windows helper. A separate Compose project, independent keys and private named volumes prevent the container demo from using the native databases. The same-origin reverse proxy serves the React build and forwards authenticated HTTP and WebSockets through Ocelot. No cloud account or additional expenditure is required.
