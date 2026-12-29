# Phase 8 · Customer and operator experience, observability and deployment

**Review status** — Days 21–24 implementation candidate. Native workflows and local telemetry verified. The Docker runtime check is outstanding. Owner review is required before a commit or Phase 9.

Codex continued the interrupted changes, integrated the preparation list and booking form, improved board summaries, recovery and keyboard access, instrumented HTTP, SQLite, outbox and AMQP, added local deployment configuration, and ran the checks below. No model or effort setting is inferred. See the [startup guide](../../README.md#phase-8-local-demo), [operational decisions](../11-ArchitectureDecisions.md) and [manual checks](#owner-walkthrough).

## Environment and boundaries

Windows, .NET SDK 9.0.321, Node 24.13.0, npm 11.16.0, PowerShell 7 and Microsoft Edge via Playwright. The native demo was using the ordinary Release output, so tests used a separate output directory, generated keys, temporary SQLite files, two synthetic tenants, Gateway on 15000, APIs on 15001–15004 and Vite on 15173. A separate loopback RabbitMQ 4.2.3 instance with Erlang/OTP 27 served real AMQP. Per-run bindings isolated delivery. The broker outage controller ran outside the application. The tests never stopped the owner's hosts or used their databases.

## Executed checks

| Check | Actual result |
| --- | --- |
| Restore and Release build | Restore succeeded with NuGet audit disabled for this run. Final solution build succeeded with 0 warnings and 0 errors. All five HTTP entry points published to isolated directories. Checked expected DLLs, Ocelot configuration and absence of local databases or PEM files. |
| Backend | **73 passed, 0 failed, 0 skipped**. 11 Gateway and 62 service tests. Retained all 67 prior cases. Added two correlated problem cases, production verification key readiness, unavailable SQLite, missing migration and delayed trace propagation. Extended the lost-confirm test to measure the retry counter. Real quorum delivery, redelivery, delayed retry and parking were enabled alongside controlled publisher tests. |
| Web | ESLint and TypeScript/Vite production build passed. Rollup discarded two misplaced PURE comments in the installed SignalR client. No new web runtime dependencies. |
| Browser | Edge through Ocelot with live AMQP passed the normal journey and the outage variant. Final expanded run passed 1/1 in about 2.1 minutes. The integrated scenario covers multiple roles, two businesses, invalid authentication, stale commands, concurrent dispatch, sign-out, token renewal, inbox ordering, reconnect, cancellation and no-show. |
| Store and host probes | Fresh EF migrations ran against private stores. A deliberately missing migration produced 503 without a file path, and liveness remained 200. A separate read-only fixture detected an inaccessible database. Native production smoke checked live, ready and details on Identity, Business, Queue, Notification and Gateway. Gateway reported its verification key. |
| Native deployment check | A separate helper fixture started all five published .NET hosts on ports 18500–18504. A temporary loopback HTTPS relay on 18080 forwarded registration to the real Gateway. Owner login, registration, customer membership and logout succeeded with the generated certificate and private trust policy. Sample JSON logs contained service and correlation fields. The check found no fixture logins, passwords, tenant UUID, credential headers, access-token query parameters, private PEM markers or connection strings. The relay exercised the helper, outside nginx. |
| OTLP | Actual OpenTelemetry Collector **0.167.0** and Jaeger **2.23.0** on loopback. Both binaries validated their YAML. The final native configs started with HTTP 200 for viewer, collector health and metrics. Edge captured the viewer. The trace script verified direct parent relationships and screened attributes. |
| Compose | Standalone Compose **5.8.1** accepted the base plus overlay with config --quiet. Parsed the resolved nine-service model in memory, checked tenant and credential agreement, isolated stores, loopback ports, TLS origin and signing-key scope. Checked native and Compose helper initialization in a scratch workspace, including repeat Init. |
| Unexecuted | No Docker CLI or engine was available. No image pull, Dockerfile build, actual nginx or WebSocket proxy in a container, container readiness, named-volume restart, full Compose demo or Linux permission check ran. No external deployment. |

### Commands and corrections

```powershell
dotnet restore Turnora.slnx --disable-parallel -p:NuGetAudit=false
dotnet build Turnora.slnx -c Release --no-restore -p:BaseOutputPath=bin/phase8/ -m:1 --disable-build-servers -v:q
# Use the three TURNORA_TEST_* broker variables from the Phase 7 evidence.
dotnet test Turnora.slnx -c Release --no-build -p:BaseOutputPath=bin/phase8/ -m:1 --logger "console;verbosity=minimal"
npm.cmd run lint --prefix src/Web/Turnora.Web
npm.cmd run build --prefix src/Web/Turnora.Web
$env:TURNORA_TEST_CONFIGURATION = 'phase8/Release'
$env:PLAYWRIGHT_CHANNEL = 'msedge'
$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://127.0.0.1:14328'
$env:OTEL_BSP_SCHEDULE_DELAY = '750'
$env:OTEL_METRIC_EXPORT_INTERVAL = '3500'
Set-Location src/Web/Turnora.Web
npm.cmd run test:e2e -- --reporter=list
```

The [isolated broker variables and outage procedure](phase-07-realtime-notifications.md#reproduce) apply. Run the outage variant with TURNORA_TEST_OUTAGE set to 1 and an external controller for the disposable instance. Pause its RabbitMQ application on the fixture prompt and resume after the backlog message. Remove the outage variable for the ordinary run. Without broker variables the live branch is bypassed. Use the [two Compose files and generated env file](../../README.md#optional-local-compose-stack) with config --quiet to repeat structural validation. The local check used a standalone Compose CLI in place of the Docker plugin.

An intermediate production test returned 500 when the public key setting was blank. An empty setting now provides no signing key. Production readiness reports 503 and liveness stays 200. Signature validation remains required. The expanded Edge scenario initially timed out waiting for a retry control. The first availability request could consume the one-shot failure before the date change. Waiting for initial loading to finish and intercepting only the target date fixed the test. The passing run verified a disabled submit during the failure, keyboard service selection, a successful refresh and one booking POST. The failure was injected by Playwright. Business unavailability used a real stopped host and produced a correlated 503 with Retry-After through Ocelot.

## Failure and recovery observations

- Business and Queue were stopped and restarted in the disposable browser fixture. A stale check-in returned 412 with its domain error. The board recovered and refreshed from authorized HTTP reads.
- Notification interruption switched the UI to reconnecting or polling. Even while the real broker was paused, service completion succeeded, and ten walk-ins and ten corresponding cancellations committed. Queue and Notification remained ready. A direct sample during the outage showed Queue ready **200**, broker **503** and oldest pending **57 s**.
- The Collector exposed oldest outbox age at **51 s** during the pause, a publish retry, parked depth **0**, one busy counter and one empty-queue conflict. HTTP duration counts included three successful dispatch requests at Queue, one forbidden and two conflicts. These are observations from a disposable run. The parked-depth gauge was observed at zero. Parking behavior was separately tested against RabbitMQ.
- After recovery the customer inbox contained **20 versions across ten visits**, and the tracked customer's four versions reconciled. Queue oldest pending age returned to zero on HTTP. SignalR returned to Live. Subsequent cancellation and no-show checks also passed.

## Distributed trace

[Jaeger timeline](phase-08-dispatch.png) · [Allowlisted parent tree and timings](phase-08-trace.json) · [Verification script](../../scripts/inspect-trace.ps1)

![Gateway dispatch through Queue, Identity, messaging and Notification](phase-08-dispatch.png)

Trace `e5b6af08d08e060cee2b5e085e71f322` contains **20 spans**. Gateway dispatch took 47.891 ms. Ocelot's outbound HTTP client parented the Queue request, which also reached Identity and SQLite. The committed outbox parent connected the later publisher (7.697 ms) to the Queue request. RabbitMQ carried the producer ID to Notification (5.913 ms), whose child SQLite commands persisted the customer updates. The broker boundary is represented by publish and consume activities. The capture measures this single demo path only. Jaeger memory resets on shutdown. Repeat dispatch for a new live trace.

## Screen review

| View | Desktop | Laptop | Tablet | Phone |
| --- | --- | --- | --- | --- |
| Arrival and preparation | [1440](phase-08-screens/booking-1440.png) | [1280](phase-08-screens/booking-1280.png) | [768](phase-08-screens/booking-768.png) | [390](phase-08-screens/booking-390.png) |
| Operator board | [1440](phase-08-screens/queue-board-1440.png) | [1280](phase-08-screens/queue-board-1280.png) | [768](phase-08-screens/queue-board-768.png) | [390](phase-08-screens/queue-board-390.png) |
| Customer progress | [1440](phase-08-screens/queue-tracker-1440.png) | [1280](phase-08-screens/queue-tracker-1280.png) | [768](phase-08-screens/queue-tracker-768.png) | [390](phase-08-screens/queue-tracker-390.png) |
| In service | [1440](phase-08-screens/at-counter-1440.png) | [1280](phase-08-screens/at-counter-1280.png) | [768](phase-08-screens/at-counter-768.png) | [390](phase-08-screens/at-counter-390.png) |
| Completion | [1440](phase-08-screens/closed-today-1440.png) | [1280](phase-08-screens/closed-today-1280.png) | [768](phase-08-screens/closed-today-768.png) | [390](phase-08-screens/closed-today-390.png) |

Edge checked 1440×900, 1280×800, 768×1024 and 390×844. It switched between normal and reduced motion, compared entrance dimensions before and after animation, tested horizontal overflow and control hit targets, and exercised focus, Enter, Escape and disabled actions. Screenshots disable animations for capture and mask customer references. The scenario also checked the landing, sign-in, owner catalog, creation, walk-in, customer service detail, reserved and waiting screens. Automated checks cover selected interactions and geometry. Full assistive-technology certification is outside this run.

## Owner walkthrough

1. Follow the [native instructions](../../README.md#phase-8-local-demo) on an isolated workspace. Start RabbitMQ, the two optional telemetry processes and the six application terminals. Check each host's live and ready responses. Use generated accounts privately in separate browser profiles.
2. Create a service with two preparation items. Open the customer checklist with Enter. Choose arrival, confirm the selected service and reserve an open window. Inspect the arrival instructions. A reservation alone grants no token.
3. During the arrival window confirm presence on the staff board. Add a walk-in as a second account if desired. Verify order, estimated wait and counter availability. Dispatch once. Check the tracker, complete service and expand the customer's recent updates. Save the dispatch response correlation ID and follow the trace instructions.
4. On a disposable instance pause the broker, compare Queue readiness with broker health, make a valid transition, and resume. Check that pending age drains and history reconciles. Stop the collector to observe that ordinary booking and dispatch remain independent of export. Avoid destructive recovery on any persistent demo.
5. On an available Docker engine, run the overlay from the README. Verify the HTTPS catalog and authenticated WebSocket upgrade, check each service with compose ps and repeat the customer journey. Use down without removing volumes, restart, and confirm the history survives. Record this outstanding runtime result before accepting the deployment criterion.

## Scope and review

Changes cover React and Playwright, shared observability and security, Gateway and four mandatory APIs, two test projects, deploy files, the demo helper, trace inspector and documentation. Each database remains private. Booking constraints, FIFO, outbox/inbox transactions, v1 payloads and access rules remain in force. The original days 21–24 scope ends here. The owner retains the commit and next-phase decision.
