# Phase 6 · FIFO counter operations

Base revision: fe399a3. The approved days 13–16 slice extends Phase 5 intake. Booking reserves an arrival window. Staff confirmation assigns the next business-local token during that window. A walk-in receives the same kind of token on arrival. A single dispatch command selects the oldest waiting token and starts service at the idle counter.

## Implementation under review

| Area | Files and behavior |
| --- | --- |
| Queue domain and application | VisitFlow defines guarded transitions and the active-service remaining-time calculation. Intake.cs defines the additive visit token and board contract. |
| Queue storage | QueueFlowStore and IntakeStore share journaling. An immediate SQLite transaction selects the FIFO head, checks the version when applicable, updates the visit, and writes its history, pending outbox envelope and actor-scoped receipt. VisitServiceTimes adds nullable StartedAt and EndedAt columns. Existing tokens and reservations survive migration. |
| HTTP | IntakeEndpoints, Queue Program, Gateway Program and ocelot.json expose the authenticated board and commands. Visit-specific writes use If-Match and all writes use Idempotency-Key. The original response can be replayed by the same actor. Customer reads and cancellation use the verified tenant and subject. |
| React | QueueFlow.tsx supplies the operator board, confirmation dialog, visible loading and error states, and customer tracker. VisitIntake and CatalogWorkspace integrate these views with the catalog and in-memory session. Board and tracker refresh using authenticated HTTP while visible, on return to the tab, or on explicit refresh. |
| Verification | QueueFlowTests exercises real SQLite and the domain. The browser test runs native Identity, Business, Ocelot, Queue, React and Edge. Turnora.Queue.BrowserHost runs the production Queue entry point with a fixed business clock for the existing fixture booking. JWT time remains real. |

## Reproduction

Use SDK 9.0.321. The following commands run in Windows PowerShell. Run the browser test with Microsoft Edge installed and test ports 15000–15003 and 15173 free. The test copies the gateway route map to its temporary directory, substitutes test ports, generates ephemeral keys and uses disposable SQLite files. The interactive demo uses different ports and stores.

```powershell
dotnet restore Turnora.slnx --disable-parallel -p:NuGetAudit=false
dotnet build Turnora.slnx -c Release --no-restore -m:1 --disable-build-servers -v:q
dotnet test Turnora.slnx -c Release --no-build -m:1 --verbosity quiet
Set-Location src/Web/Turnora.Web
npm.cmd run lint
npm.cmd run build
$env:PLAYWRIGHT_CHANNEL = 'msedge'
$env:TURNORA_TEST_CONFIGURATION = 'Release'
npm.cmd run test:e2e
```

The [README](../../README.md) gives interactive startup and local fixture instructions using PowerShell 7. The [API contracts](../06-APIContracts.md) document check-in, dispatch, complete, cancel and no-show.

## Limits

Estimates use snapshotted service durations, active-service elapsed time and earlier waiting visits. They are approximate. A stopped service can leave a stale board visible with an error. Refresh after recovery to retrieve authoritative state. The business-local board includes all unresolved reservations and visits closed today. Pending outbox records remain local for a later delivery milestone.

## Executed checks

| Check | Actual result |
| --- | --- |
| SDK and restore | SDK 9.0.321. Release dependencies restored successfully. |
| Backend build | Release build succeeded, 0 warnings, 0 errors. |
| Backend regression | 58 passed, 0 failed, 0 skipped. Gateway 8 and services 50. Includes the 48 earlier tests and 10 Phase 6 cases. |
| SQLite and concurrency | The tests upgraded a populated Phase 5 schema, preserved tokens, exercised concurrent dispatch and replay, verified reserved-window boundaries, prevented cross-tenant and other-customer cancellation, checked estimates before and after active-service overrun, and rolled back a mutation on injected outbox failure. |
| Frontend | ESLint exited 0. TypeScript and Vite production build succeeded with 38 modules transformed. |
| Microsoft Edge through Ocelot | One multi-host scenario passed in 2.2 minutes. Edge booked a real reservation, staff checked it in as token 2 behind walk-in token 1, and dispatch started token 1. Replaying the same staff command returned the original visit. A second dispatch while busy returned 409. |
| Customer tracking | Token 2 saw one ahead and a 15-minute estimate from the active service snapshot. After the first service completed, dispatch selected the booked customer. Advancing the browser poll timer triggered an authenticated read and the tracker displayed In service. Staff completed the visit and both visits appeared under Closed today. |
| Outage and recovery | The test stopped its Queue host, held the first board read long enough to observe the loading skeleton, then released it and observed the error alert. After Queue restarted on the same SQLite file, Refresh queue recovered the board and staff successfully checked in the reservation. |
| Authorization and guards | Anonymous board read returned 401. Customer staff operations returned 403. Foreign-tenant visit transitions and another customer's cancellation returned 404. Missing and stale check-in preconditions returned 428 and 412. The other tenant had no waiting visit to dispatch. The scenario also verified overdue no-show and customer cancellation. |
| Responsive and motion | At 1440×900, 1280×800, 768×1024 and 390×844 the browser checked viewport bounds, control-center hit targets and stable entrance dimensions. It verified normal entrance animation and suppression under reduced motion. All four Phase 6 views were captured and visually reviewed. No page errors were observed. Frame rate was not benchmarked. |

### Validation fixes

The interrupted run encountered a 503 immediately after restarting Business. The final scenario waits for the authenticated offering lookup in addition to the store probe. The dispatch replay check reuses the original staff actor and key; the receipt is scoped to both. These changes are in the browser harness. The operator-board outage check stops only the disposable Queue instance.

## Screen evidence

![Queue workflow across four viewport sizes](phase-06-screens/overview.jpg)

| Screen | Desktop | Laptop | Tablet | Mobile |
| --- | --- | --- | --- | --- |
| queue-board | [1440 px](phase-06-screens/queue-board-1440.png) | [1280 px](phase-06-screens/queue-board-1280.png) | [768 px](phase-06-screens/queue-board-768.png) | [390 px](phase-06-screens/queue-board-390.png) |
| queue-tracker | [1440 px](phase-06-screens/queue-tracker-1440.png) | [1280 px](phase-06-screens/queue-tracker-1280.png) | [768 px](phase-06-screens/queue-tracker-768.png) | [390 px](phase-06-screens/queue-tracker-390.png) |
| at-counter | [1440 px](phase-06-screens/at-counter-1440.png) | [1280 px](phase-06-screens/at-counter-1280.png) | [768 px](phase-06-screens/at-counter-768.png) | [390 px](phase-06-screens/at-counter-390.png) |
| closed-today | [1440 px](phase-06-screens/closed-today-1440.png) | [1280 px](phase-06-screens/closed-today-1280.png) | [768 px](phase-06-screens/closed-today-768.png) | [390 px](phase-06-screens/closed-today-390.png) |
