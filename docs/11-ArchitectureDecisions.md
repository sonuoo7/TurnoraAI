# 11 · Architecture decision record

All entries are proposed for owner review. The requested stack sets the technical direction. The choices below define how it fits the local, 30-day build.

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

A changed decision should record its date, owner, rationale, affected contracts and migration or test implications. Open product questions are recorded in [MVP scope](12-MVP-Scope.md).
