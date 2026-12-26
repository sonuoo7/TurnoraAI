# 02 · Software requirements specification

A business is the tenant and operates one counter. An owner also has operator privileges. Each customer signs in to a single business context. Seeded identities, memberships, businesses and operating calendars support a repeatable local demo.

| ID | Mandatory behavior | Acceptance example |
| --- | --- | --- |
| F1 | Authenticate an existing account for an authorized business | An unassigned business receives no token. A customer cannot call an operator action. |
| F2 | Owner creates offerings with a preparation checklist and expected counter duration | A customer reads the checklist before booking. A visit retains the checklist effective at creation. |
| F3 | Show available arrival windows and book one per counter window | Two customers race for one window. Exactly one gets a booking. Cancellation before arrival releases it. |
| F4 | Operator checks in a booking or registers a walk-in for an existing customer | Only physical check-in puts a visit in dispatch order. One customer may hold one open visit per business. |
| F5 | Dispatch fairly and enforce legal transitions | With two eligible arrivals and two operators pressing Next, only the earliest starts and only one occupies the counter. |
| F6 | Customer can view or cancel their own eligible visit | A different customer's ID reveals no visit data. Cancellation cannot interrupt service underway. |
| F7 | Show count ahead, estimated minutes and preparation instructions | For a waiting customer, active service and earlier waiting visits contribute to the estimate. An empty counter gives zero minutes. |
| F8 | Deliver durable in-app notices and live change hints | A disconnected client reads missed notices after reconnect. Broker redelivery produces one notice per event. |
| F9 | Operator can complete service or close a missed booking | Terminal visits remain inspectable. An absent booking never blocks dispatch. |

## Quality targets for acceptance

| ID | Target on the demo machine | Verification |
| --- | --- | --- |
| Q1 | Tenant and subject isolation across HTTP, notifications and live delivery | Exercise two businesses with overlapping roles and two customers in one business. |
| Q2 | No duplicate business effect after retries, stale writes or consumer restart | Run the concurrency and interruption scenarios in the test plan. |
| Q3 | With 20 concurrent readers, p95 status read under 500 ms and p95 committed change to notice under 3 s on a healthy stack | Time at least 200 reads and 100 changes after warm-up. Record machine and dataset. |
| Q4 | Broker downtime permits local visit commits and backlog recovery after restart | Stop broker for 60 s, create changes, restore it and reconcile notices within 60 s for 20 changes. |
| Q5 | Operator can identify a failing component and trace one visit mutation | Inspect readiness, correlated logs and an HTTP-to-consumer trace without customer content. |
| Q6 | Reproduce the core demo locally within the 30-day solo budget | Start from clean volumes, seed synthetic data, and exercise booking through completion with optional profiles off. |

All thresholds are proposed test targets. The committed feature boundary and review questions are in [MVP scope](12-MVP-Scope.md).
