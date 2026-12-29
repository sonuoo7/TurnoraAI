# 04 · Low-level design

Queue and Scheduling uses Clean Architecture. Domain types enforce legal state changes. Application handlers coordinate authorization, time, schedule selection and persistence through narrow ports. ASP.NET handlers translate HTTP input and errors. EF Core repositories, the outbox dispatcher and downstream HTTP clients implement ports at the edge. Keep simpler services organized by use case. Share envelope conventions and telemetry configuration across services, and let each service own its domain types.

```mermaid
classDiagram
  class Visit {
    +VisitId id
    +VisitState state
    +int version
    +checkIn(sequence, now)
    +start(now)
    +complete(now)
    +cancel(now)
    +markNoShow(now)
  }
  class OfferingSnapshot {
    +string name
    +int durationMinutes
    +string[] checklist
  }
  class DispatchHandler
  class QueueStore {
    <<interface>>
    +beginWrite()
    +earliestWaiting(tenant)
    +commit()
  }
  class Clock {
    <<interface>>
    +utcNow()
  }
  class SqliteQueueStore
  Visit *-- OfferingSnapshot
  DispatchHandler --> QueueStore
  DispatchHandler --> Visit
  DispatchHandler --> Clock
  SqliteQueueStore ..|> QueueStore
```

| Command | From → to | Actor and guard |
| --- | --- | --- |
| Book | new → Booked | Customer, available future window and no open visit |
| Walk in | new → Waiting | Operator, verified customer present and no open visit |
| Check in | Booked → Waiting | Operator confirms presence, from window start until strictly before window end |
| Dispatch next | Waiting → InService | Operator, idle counter, minimum waiting sequence |
| Complete | InService → Completed | Operator |
| Cancel | Booked or Waiting → Cancelled | Visit customer or operator |
| Mark no-show | Booked → NoShow | Operator at or after window end |

Terminal states have no outgoing transitions. Late customers can enter as walk-ins after closing the missed booking. Staff must resolve a missed booking before its customer can open another visit. The server assigns monotonically increasing check-in sequence numbers per business in the same transaction as entry into Waiting. Reservations confer no dispatch priority. Given finite service times and continuing dispatch, later arrivals cannot overtake a waiting customer.

## Availability and wait calculation

The seeded calendar uses fixed 30-minute arrival windows within one daily opening interval, seven days a week, in the business's configured zone. For the demo choose a zone without daylight saving. Generate future starts within the next seven local calendar dates including today. Compare instants in UTC. One reservation per window paces booked arrivals. Walk-ins use the same counter. Window capacity does not imply a guaranteed service start.

For Waiting, count the active visit plus waiting rows with lower sequence. Estimated minutes are the sum of those waiting rows' snapshotted durations plus the active visit's remaining estimate, floored at zero. Round the final total up to a whole minute. Example: an active 15-minute intake started 6 minutes ago and an earlier 10-minute walk-in give 2 ahead and 19 minutes. Show the estimate timestamp and label it approximate. A booked customer has no queue position until check-in.

## Atomic command protocol

Validate credentials and input, and look up an existing command receipt before remote validation. For a new command, take a short SQLite immediate write transaction. Recheck the receipt, tenant, expected aggregate version where applicable, eligibility and capacity under the write lock. Allocate sequence if needed, change one visit, increment its version, append history and outbox, and save the successful response receipt. Commit before replying. Use an EF concurrency token on the integer version and unique indexes as final guards. Dispatch selects its candidate inside this transaction. A second dispatch sees a busy counter. Bound lock retries with jitter to one second, then return retryable 503.

```mermaid
sequenceDiagram
  actor S as Operator
  participant G as Ocelot
  participant Q as Queue
  participant DB as Queue SQLite
  participant R as RabbitMQ
  participant N as Notification
  participant C as Customer
  S->>G: Dispatch next with command key
  G->>Q: Forward authenticated command
  Q->>DB: Lock, select earliest, save visit, history, receipt and event
  DB-->>Q: Commit
  Q-->>S: 200 InService via gateway
  Q->>R: Publish pending event
  R-->>Q: Publisher confirm
  Q->>DB: Mark published
  R->>N: Deliver event
  N->>N: Commit inbox marker and notice together
  N->>R: Acknowledge
  N-->>C: Best-effort change hint via hub
  C->>G: Read own authoritative visit
```

## Phase 7 workers and refresh

OutboxPublisher selects due pending events, takes a 45-second lease by comparing the current attempt number and due time, then sends outside the SQLite transaction. Completion updates match both lease and incremented attempt. A failure reschedules that row. Shutdown or crash leaves a lease eligible for reclamation after expiry. The AMQP channel has one owner and reconnects with fresh topology and confirm tracking.

NoticeConsumer pulls bounded batches with explicit acknowledgements. NoticeDb.Record commits the inbox and immutable customer notice before FlowHints addresses any group. Live send failure does not roll back history. A duplicate marker skips both insertion and fan-out. NoticeQuery reads only the two authenticated dimensions before pagination. The UI fetches estimates even when a hint concerns another customer, since a counter change can affect everyone in line.

## Phase 8 request and recovery path

1. The request middleware normalizes the method and route, measures elapsed time and emits one structured completion record. The problem handler assigns the current trace ID and maps unhandled failures before response headers start. Domain handlers keep their own fault codes and concurrency semantics.
2. Ocelot selects the configured service host for each fixed downstream port. Its HTTP client propagates a child span. The API service validates JWT membership and applies the normal business rules.
3. EF command lifecycle events start and stop client spans only inside an activity. Queue records the W3C parent on the existing outbox row. Publishing after commit and consuming the delivery create separate producer and consumer spans. Only a durable inbox commit permits the success hint.
4. React carries the selected offering into arrival selection. Changing date clears the chosen window. A failed availability read keeps booking disabled until a successful read and a new selection. Submission guards protect the command. Operators refresh the board after competing writes. Changes to visit state update guidance and history via authorized reads.
5. Startup migrates each store. Ready checks verify connectivity, pending migrations and a trivial query. AMQP connectivity and oldest pending event age are independent diagnostics. The API can serve a valid dispatch during an outage.
