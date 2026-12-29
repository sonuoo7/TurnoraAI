# 03 · High-level design

Deploy one instance of each mandatory component on a local Docker Compose network. The browser reaches one HTTPS origin. A frontend web server serves the React build and forwards API and hub traffic to Ocelot. Ocelot routes versioned requests, SignalR negotiation and WebSocket upgrades. Services validate tokens independently.

```mermaid
flowchart LR
  U[Customer or operator browser] --> UI[React and same-origin web server]
  UI --> G[Ocelot gateway]
  G --> I[Identity]
  G --> B[Business]
  B -->|Validate live session before catalog access| I
  G --> Q[Queue and Scheduling]
  G --> N[Notification and SignalR]
  I --> ID[(Identity SQLite)]
  B --> BD[(Business SQLite)]
  Q --> QD[(Queue SQLite)]
  N --> ND[(Notification SQLite)]
  Q -->|Read offering with caller token| B
  Q -->|Resolve walk-in customer| I
  Q -->|Outbox publisher| R[RabbitMQ]
  R -->|Visit changes| N
  N -.->|Live hints via gateway| U
  G -.-> T[Local OpenTelemetry collector]
  Q -.-> T
  N -.-> T
  AI[Optional Intelligence] -.-> O[Local Ollama]
  AI -.-> AD[(Intelligence SQLite)]
  DEV[Optional simulator] -.-> M[MQTT broker]
  M -.-> D[Optional IoT adapter]
  D -.-> DD[(IoT SQLite)]
```

| Boundary | Authority and dependency |
| --- | --- |
| Identity | Account credentials, memberships, tenant-bound JWT and customer lookup. Demo bootstrap creates two businesses' memberships with stable business identifiers. |
| Business | Business profile and service offerings. Owner configures duration and checklist. Tenant-scoped read at intake supplies an immutable snapshot. |
| Queue and Scheduling | Operating calendar, window availability, visit state, history, scheduling rule and estimates. All dispatch decisions occur in one database transaction. |
| Notification | Durable customer inbox and authenticated SignalR hub. A visit event becomes a customer notice and triggers invalidation hints. The client fetches authoritative state. |
| Intelligence (optional) | Authenticated retrieval of approved tenant preparation text, source attribution and local Ollama inference. Private document index. |
| IoT (optional) | Isolated simulated MQTT observations and tenant/device mapping. Read-only demo telemetry. |

## Failure boundaries and operations

The React entry point keeps the public visit guide at `/` and tenant sign-in at `/catalog`. CatalogPage hydrates the authenticated profile, business and offering list through the existing in-memory session client. CatalogWorkspace presents a read-only directory and preparation details to members and exposes creation to owners. An offering card opens details from the authorized catalog response. The browser never calls the private snapshot endpoint. The desktop sidebar becomes a top navigation bar on tablet and mobile.

Booking and walk-in intake require a successful offering lookup. Walk-in intake also verifies the supplied customer at Identity. Bound each lookup to two seconds and return a retryable 503 on dependency failure before opening a write transaction. Existing visits can proceed using their snapshots. A stale availability read is resolved by the booking transaction. Outbox delivery is asynchronous, so notification lag cannot undo intake.

Each database sits on its own named local volume. RabbitMQ has a persistent volume. A single active service instance owns each SQLite writer workload. Startup applies that service's migrations before readiness. Use per-service liveness (process responsive) and readiness (schema current and own store reachable). Report broker connection and oldest pending event age separately. The queue API can remain ready during broker downtime.

Use Serilog structured console logs and OpenTelemetry HTTP, database and messaging spans from every service and gateway. Export via OTLP to a local collector with a local trace viewer. Track request latency, dispatch conflicts, outbox age, retry counts and dead-letter depth. Exclude business and customer IDs from metric dimensions. Record trace context with the outbox entry so the consumer trace can be followed after the original request ends.

Phase 7 verified JWT forwarding, negotiation and WebSocket reconnection through Ocelot. The HTTP queue reader works independently when a socket cannot be established. Long polling through SignalR remains outside this release.

## Phase 5 boundary

Queue owns the counter calendar, visit creation and recorded intake facts. Customer and staff screens are views within the authenticated catalog workspace. Queue checks the live session on each protected call, including receipt replays. New visits additionally require tenant-bound directory lookups before the write transaction. Existing visit reads and matching receipt replays can continue during a Business outage. Version-one events accumulate in the local outbox for the later publisher.

## Phase 7 delivery path

The local deployment runs one Queue writer and one Notification instance. RabbitMQ carries durable events. SignalR carries short-lived hints. The application reads the queue and estimates through the existing Queue HTTP API in all connection states.

```mermaid
sequenceDiagram
    participant Q as Queue
    participant O as Queue SQLite
    participant R as RabbitMQ
    participant N as Notification
    participant D as Notification SQLite
    participant G as Ocelot
    participant W as Browser
    Q->>O: Commit visit, history, receipt and VisitChanged
    Q-->>G: Command response
    Q->>O: Claim due event
    Q->>R: Mandatory persistent publish
    R-->>Q: Publisher confirm
    Q->>O: Mark published if lease still owned
    R->>N: Unacknowledged delivery
    N->>D: Commit consumer marker and private notice
    N-->>G: Authorized group invalidation
    G-->>W: WebSocket hint
    N->>R: Acknowledge
    W->>G: Authenticated visit or board GET
    G->>Q: Read current Queue state
    W->>G: Customer inbox GET
    G->>N: List by business and subject
```

The browser uses WebSockets through the same origin and Ocelot. Authenticated HTTP polling supplies fallback and periodic reconciliation. One Notification host owns all hub connections. Adding hosts would require an approved fan-out strategy. The broker can be offline while Queue commits commands. See [delivery behavior](07-EventContracts.md).

## Phase 8 local deployment and telemetry

The Windows processes and the Compose project run the same Gateway and service binaries. Vite proxies the native web app. The container web server proxies the same API and hub paths through Ocelot. Each stateful service has an independent persistent SQLite directory. Queue and Notification keep writing their own stores when messaging is down.

```mermaid
flowchart LR
  Web[React via Vite or nginx] --> Gateway[Ocelot]
  Gateway --> Identity
  Gateway --> Business
  Gateway --> Queue
  Gateway --> Notification
  Queue -->|confirmed publication| Broker[RabbitMQ]
  Broker -->|delivery| Notification
  Gateway -. OTLP .-> Collector
  Queue -. OTLP .-> Collector
  Notification -. OTLP .-> Collector
  Identity -. OTLP .-> Collector
  Business -. OTLP .-> Collector
  Collector -->|trace batches| Jaeger
  Collector -->|metrics| Scrape[Loopback Prometheus endpoint]
```

The full local stack includes the five mandatory ASP.NET hosts, web app, broker, viewer and collector. The optional Intelligence scaffold stays outside the demonstration. In-memory traces and recent metrics are disposable. Neither exporter availability nor broker connectivity participates in the visit transaction.
