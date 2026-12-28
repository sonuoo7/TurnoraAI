# Phase 7 · Realtime visit notices

**Review status** — Ready for owner review on top of the Phase 6 commit. Local implementation and evidence only. No commit, publication or next-phase work.

The approved days 17–20 request was to deliver committed queue transitions reliably and give each connected user enough information to refresh their own view. Codex resumed the existing publisher, event parser and notice storage changes. It completed the consumer, private migration, gateway, authenticated hub, React tracking and verification. The owner retains the decision on accepting this change.

## Results on the final candidate

Windows, .NET SDK 9.0.321, Release/net9.0, Node 24.13.0, npm 11.16.0 and Microsoft Edge. The test used the real single-node RabbitMQ 4.2.3 application with Erlang/OTP 27 on 127.0.0.1:25680. The fixture ran from portable Windows distributions. Docker was unavailable. No Compose runtime, cluster, internet transport or paid service was required for this run.

| Check | Observed result |
| --- | --- |
| Restore | `dotnet restore Turnora.slnx --disable-parallel -p:NuGetAudit=false` succeeded. Vulnerability auditing was disabled for this restore. |
| Backend build | `dotnet build Turnora.slnx -c Release --no-restore -m:1 --disable-build-servers -v:q` passed, zero warnings and zero errors. Applied the new Notification migration to fresh SQLite stores. |
| Regression | `dotnet test Turnora.slnx -c Release --no-build -m:1` passed 67/67, 8 gateway and 59 service tests. Zero skipped. Includes 58 earlier tests and nine new cases. The AMQP fact was enabled. |
| Web | `npm.cmd run lint` and `npm.cmd run build` in the web directory exited 0. TypeScript and Vite completed. Rollup removed two misplaced optimization comments in SignalR's Utils module. |
| Live Edge | `npm.cmd run test:e2e` passed 1/1 integrated scenario, one worker, about 2.8 minutes including the outage. Ocelot served live API, negotiation and WebSocket traffic. No uncaught page errors. |
| Layout | Tested at 1440×900, 1280×800, 768×1024 and 390×844. Checked viewport overflow and control bounds, center-point hit testing, entrance geometry and reduced motion. The four live views generated 16 screenshots below. |

The first broker run returned the more specific PublishReturnException for mandatory unroutable delivery. The integration assertion now checks that exact return. The first browser pass found both history and current status matching a cancellation assertion. The test now checks the current status element. One Edge launch failed when fixture-only environment settings interfered with browser startup. The successful controller ran with the browser's normal environment and separate fixture-only settings for the broker CLI.

## What ran

**Controlled transport and SQLite.** RealtimeTests injects a failed confirmation into the actual outbox publisher. It checks persisted retry time, stable ID, lost lease recovery, concurrent claims and positive confirmation. Trigger-induced store failure rolls back the marker and notice together. Reopening and replaying leaves one notice. The query tests reverse versions, filter by tenant and subject, and reject transferred cursors. Invalid IDs, schema versions and state pairs are rejected. A controlled confirmed sender checks all retry destinations, exhaustion and failure to confirm the redirect. FlowAuthenticationTests presents expired signed credentials directly to the Notification API and hub negotiation. Both return 401.

**Live RabbitMQ.** The integration case uses an isolated exchange and quorum queues. Queue published a persistent event from the SQLite outbox. A real failing SQLite trigger sent the delivery through the first TTL retry. Redelivery retained the attempt header. The test committed the notice, negatively acknowledged the delivery with requeue, observed the redelivery flag, processed an additional copy with the same event ID and counted one durable marker and one notice. Invalid JSON structure reached the parking queue. An unroutable mandatory send failed. The 5- and 30-second routes are covered by destination assertions, not by separate wall-clock measurements.

**Edge and tenant boundaries.** The temporary browser stack used Vite 15173, Ocelot 15000, Identity 15001, Business 15002, Queue 15003 and Notification 15004. The harness generated disposable databases, key material and accounts. Only the test Queue host used a controlled service clock. The scenario retained intake contention, restart and idempotency replay, staff-confirmed check-in, FIFO service, estimates, cancellation and no-show. It exercised staff and customer views and four concurrent SignalR observers. Client-supplied business and role parameters had no authority. Staff received an empty board hint, the same-tenant peer received only the empty queue hint, the intended customer also received a private visit invalidation, and the observer from another business received nothing. Customer inbox and cursor isolation were tested through Ocelot. Staff inbox access returned 403. Anonymous negotiation and inbox reads returned 401. An invalid origin returned 403. After logout, the inbox, negotiation and attempted hub connection were refused.

**Recovery.** The staff board detected Queue unavailability and recovered after Queue restart. A second actor changed the customer state and Edge refreshed the tracker without advancing the periodic polling clock. The tracker listed three updates. Stopping Notification disconnected the staff hub and showed reconnect/polling feedback. The completion command still returned 200. Advancing the browser timer exercised the HTTP fallback. After Notification restarted, Live returned and the completed visit had versions 1–4. Customer sign-in later recovered completion and the subsequent walk-in and cancellation from the inbox. The recent history contained six notices, including exactly one completion. Live refresh also brought the new walk-in to the reconnected operator board.

**Broker outage drill.** A separate controller stopped the disposable RabbitMQ application with `rabbitmqctl stop_app`, waited 60 seconds and ran `start_app`. The Erlang VM remained running. Queue's AMQP probe reported 503 during the outage. The browser fixture confirmed ten successful walk-ins and ten cancellations for a second-tenant customer while AMQP was unavailable. An independent service completion also committed while Notification was stopped. After broker recovery the Queue probe returned 200. Notification reopened its prior database. Edge observed all 20 backlog versions, exactly [1,2] for each of the ten visits, within the 55-second inbox assertion after Notification readiness. Queue reported zero seconds of pending age. The run did not measure precise broker-up-to-last-notice latency. The test broker, its private port mapper and test processes exited. Its local database and temporary credential were removed.

## Reproduce

Use a new local checkout, fresh SQLite stores and an isolated loopback RabbitMQ 4 node. The fixture declares durable, randomly named test topology. Use a disposable volume. Keep normal broker and service configuration out of the host test environment. Set the three test variables in the shell that launches both suites. Without the test port the live xUnit case is skipped and the browser uses HTTP-mode regression assertions.

```powershell
$env:TURNORA_TEST_PORT = Read-Host 'Loopback AMQP port'
$env:TURNORA_TEST_USER = Read-Host 'Disposable AMQP user'
$env:TURNORA_TEST_PASSWORD = Read-Host 'Disposable AMQP password' -MaskInput
$env:TURNORA_TEST_CONFIGURATION = 'Release'
$env:PLAYWRIGHT_CHANNEL = 'msedge'
dotnet restore Turnora.slnx --disable-parallel -p:NuGetAudit=false
dotnet build Turnora.slnx -c Release --no-restore -m:1 --disable-build-servers -v:q
dotnet test Turnora.slnx -c Release --no-build -m:1
Set-Location src/Web/Turnora.Web
npm.cmd ci
npm.cmd run lint
npm.cmd run build
npm.cmd run test:e2e
```

To exercise the additional outage branch, set `$env:TURNORA_TEST_OUTAGE = '1'` before the Edge command. Use a separate controller on the **disposable test instance only**. On the pause prompt stop its RabbitMQ application, wait 60 seconds, then start it. The test waits for health to change in both directions. Unset the switch for an ordinary broker-backed test. The browser harness contains no administrative broker operation. See the [startup instructions](../../README.md#phase-7-local-startup) for a manual demonstration.

## Screen evidence

| View | Desktop | Laptop | Tablet | Mobile |
| --- | --- | --- | --- | --- |
| Operator board | [1440px](phase-07-screens/queue-board-1440.png) | [1280px](phase-07-screens/queue-board-1280.png) | [768px](phase-07-screens/queue-board-768.png) | [390px](phase-07-screens/queue-board-390.png) |
| Customer position | [1440px](phase-07-screens/queue-tracker-1440.png) | [1280px](phase-07-screens/queue-tracker-1280.png) | [768px](phase-07-screens/queue-tracker-768.png) | [390px](phase-07-screens/queue-tracker-390.png) |
| Service and inbox | [1440px](phase-07-screens/at-counter-1440.png) | [1280px](phase-07-screens/at-counter-1280.png) | [768px](phase-07-screens/at-counter-768.png) | [390px](phase-07-screens/at-counter-390.png) |
| Completed visits | [1440px](phase-07-screens/closed-today-1440.png) | [1280px](phase-07-screens/closed-today-1280.png) | [768px](phase-07-screens/closed-today-768.png) | [390px](phase-07-screens/closed-today-390.png) |

Screens contain synthetic services. Staff identifiers are masked. The tracker and staff board use the same status component and a visible polling fallback. The dashboard reads the authoritative board, and customers see the current HTTP visit separately from historical notices.

## Files and decisions

- Queue/IntakeStore, Queue Program and OutboxPublisher reuse the Phase 5 transaction and Phase 6 envelopes. No Queue schema change. The historical outbox can contain a backlog when first enabled.
- BuildingBlocks/Contracts, Messaging and Security implement the v1 event validator, RabbitMQ.Client 7.2.0 session, health and recovery loop, scoped bearer extraction and Origin checks. [Event topology](../07-EventContracts.md)
- Notification Program, NoticeStore, InitialNotices migration, NoticeConsumer, NoticeHealth and FlowHub implement an independent store, Customer reads and server-only groups. [Database](../05-DatabaseDesign.md) · [API](../06-APIContracts.md) · [Security](../08-SecurityArchitecture.md)
- Gateway Program and ocelot.json, Vite proxies, catalog session, LiveFlow, QueueFlow, VisitIntake and styles connect the two screens. The web lock file pins the SignalR client. [Design](../03-HLD.md)
- RealtimeTests, FlowAuthenticationTests, isolated host probes and e2e/catalog.spec.ts provide executable checks. The demo helper launches Notification using its own database and public key. README and .env.example explain native host configuration.

## Boundaries of the evidence

One local broker node and one Notification instance were exercised. This provides no multi-node failover evidence. The outage stopped the RabbitMQ application, not a machine or full VM. A negative acknowledgement exercised the commit/ack gap. A controlled transport simulated a lost confirm. We did not forcibly kill a publisher in that instruction window. Notification process interruption exercised connection loss and recovery. No separate packet-loss injection, prolonged full Internet outage, open-socket expiry soak, production TLS deployment, multi-node fan-out or load benchmark was run. The session is checked at connection and on authorized reads. The bearer lifetime bounds residual access to hints on an existing remotely revoked connection. The Live badge represents a connected hub, not broker health. Missed best-effort hints are repaired by HTTP refresh and private durable notices.

The day 17–20 slice stops here for owner review. No optional integrations were added.
