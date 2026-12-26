# 12 · MVP scope and approval

**Mandatory demo:** At one independent repair intake counter, a customer reads what to bring, reserves an arrival window, checks in with staff and sees their progress. A second customer arrives as a walk-in. Staff dispatch the earliest checked-in customer, complete the visit and trigger a durable notice. Repeat a read with a separate business account to demonstrate isolation.

| Scope | Deliverables | Acceptance gate |
| --- | --- | --- |
| Mandatory | Four core services, React customer/operator views and owner offering creation, Ocelot, JWT, tenant-local calendar, booking, check-in, dispatch, cancellation, no-show, estimates, inbox and live hints. Include SQLite per service, concurrency guards, outbox/inbox, RabbitMQ, Compose, health, Serilog, OpenTelemetry and automated tests. | Run the repeatable demo and meet [SRS acceptance criteria](02-SRS.md) on local hardware with zero paid services. |
| Optional AI | Intelligence service with its own SQLite store, small tenant-approved preparation corpus, retrieval, citations and local Ollama. | Explicit stretch approval, adequate machine resources, evidence that another tenant's text cannot appear. On model failure show the stored checklist. |
| Optional IoT | Separate IoT service and SQLite store, local MQTT broker and simulated device sending check-in-area observations. | Operator can view a tenant-scoped observation; repeats deduplicate and simulator outage leaves dispatch unaffected. |
| Future | Multi-chair/staff calendars, guaranteed appointments, rescheduling, customer self-enrollment, multi-location operations, SMS/email, payments, repair work orders, predictive staffing, production hosting and high availability. | Revisit after operator feedback, security review and workload measurements. |

## Assumptions and questions for review

| Proposed baseline | Question for the owner |
| --- | --- |
| Repair intake is the demonstration vertical. Counter service ends at handoff. | Would a single-chair salon better match the available reviewer or operator? |
| One location, one active counter, one fixed 30-minute arrival window per booking, one reservation per window. | Will customers accept an arrival window with FIFO dispatch after check-in? |
| Staff confirm physical presence during the window. A late customer rejoins as a walk-in after no-show closure. | Is a grace period required for the pilot? |
| Demo assumes one daily opening interval, a non-DST zone, seeded memberships and synthetic data. | Which local zone, hours and sample offerings should appear in the demo? |
| Measured outcomes initially come from local tests and a manual tally. | Can an operator provide baseline wait and preparation data for a later pilot? |
| Local hardware is available for Compose; optional inference resources are unknown. | What machine should establish the performance baseline? |

Implementation begins after the owner reviews these assumptions, resolves any blocking scheduling changes and authorizes the build.
