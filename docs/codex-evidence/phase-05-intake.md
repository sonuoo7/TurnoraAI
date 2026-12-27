# Phase 5 · Arrival reservations and walk-in intake

The approved days 8–12 milestone adds the Queue and Scheduling write boundary. A customer reserves one future half-hour arrival window for their business. Staff register a physically present customer as Waiting. Only the latter receives a check-in sequence. Both flows preserve the offering name, duration and ordered preparation checklist effective at intake.

## Implementation

| Layer | Change |
| --- | --- |
| Domain and application | CounterCalendar calculates seven business-local calendar dates. Arrival distinguishes a reservation from a physical arrival. Intake authorizes its command, checks receipts, resolves the same-tenant offering and verifies a walk-in customer. |
| Infrastructure | InitialQueue creates a private SQLite schema. A single immediate write transaction rechecks the receipt, capacity and open visit before writing the visit, immutable history, pending VisitChanged v1 envelope and success receipt. Partial unique indexes guard the tenant-local invariants. |
| API and gateway | The gateway and Queue validate the JWT. Queue checks the live Identity session and enforces subject and role policies. Snapshot lookup uses the caller token on private, time-bounded HTTP calls. The five public paths are listed in the [HTTP contracts](../06-APIContracts.md). |
| React | My visit and Walk-in intake are role-specific destinations in the existing /catalog workspace. The forms reuse the session client, keyboard labels, error notices, responsive navigation and reduced-motion-aware page transition. A repeated submission with the same input retains its client key. |
| Local demo | The PowerShell helper starts Queue on 5003 using the same fixture business and public verification key, with a separate queue.db. The [README](../../README.md) covers local startup and the two-account workflow. |

## Screen evidence

The browser suite captures public-facing screens with disposable synthetic accounts. The customer UUID is masked in saved booking screenshots.

| View | Desktop 1440×900 | Laptop 1280×800 | Tablet 768×1024 | Mobile 390×844 |
| --- | --- | --- | --- | --- |
| Book arrival | [PNG](phase-05-screens/booking-1440.png) | [PNG](phase-05-screens/booking-1280.png) | [PNG](phase-05-screens/booking-768.png) | [PNG](phase-05-screens/booking-390.png) |
| Booking confirmation | [PNG](phase-05-screens/reserved-1440.png) | [PNG](phase-05-screens/reserved-1280.png) | [PNG](phase-05-screens/reserved-768.png) | [PNG](phase-05-screens/reserved-390.png) |
| Register walk-in | [PNG](phase-05-screens/walk-in-1440.png) | [PNG](phase-05-screens/walk-in-1280.png) | [PNG](phase-05-screens/walk-in-768.png) | [PNG](phase-05-screens/walk-in-390.png) |
| Walk-in confirmation | [PNG](phase-05-screens/waiting-1440.png) | [PNG](phase-05-screens/waiting-1280.png) | [PNG](phase-05-screens/waiting-768.png) | [PNG](phase-05-screens/waiting-390.png) |

## Reproduce validation

From the repository root use SDK 9.0.321 with the Debug configuration. With ports 5000–5003 and 5173 free, run:

```powershell
dotnet restore Turnora.slnx
dotnet build Turnora.slnx --no-restore -m:1 --disable-build-servers -v:q
dotnet test Turnora.slnx --no-build -m:1 --verbosity quiet
Set-Location src/Web/Turnora.Web
npm.cmd run build
npm.cmd run lint
$env:PLAYWRIGHT_CHANNEL = 'msedge'
npm.cmd run test:e2e
```

The test starts Identity, Business, Queue, Ocelot and Vite on loopback, uses the real private directory lookups, and removes its temporary hosts, keys and databases at exit. The persistent demo fixture is separate.

## Scope limits

The booking promise is arrival only. Intake records remain open at the end of this slice. Demonstrate booking and walk-in with distinct customers. Check-in of reservations, dispatch, cancellation, no-show, estimates and the operator board belong to the next transition milestone. Outbox rows are durable and unpublished. Broker delivery and notification handling belong to a later milestone.

## Executed validation

| Check | Observed result |
| --- | --- |
| SDK and restore | dotnet --version returned 9.0.321. The solution restored. Used the project-local EF Core 9.0.23 tool to generate InitialQueue. |
| Final solution build | All projects built. Zero warnings and zero errors. An earlier overlapping build encountered a Windows output-file lock. The final serialized build succeeded. |
| Backend automation | 48 passed, zero failed or skipped. Gateway 8, services 40. The four new cases cover calendar boundaries, competing bookings, concurrent walk-in replay with subject/tenant predicates, and rollback on outbox failure. |
| Production web build and lint | TypeScript and Vite built 37 modules. ESLint exited 0. |
| Microsoft Edge, real Ocelot and native hosts | One full multistep scenario passed. Test duration 58.1 seconds. Owner registered a walk-in, Customer booked and read the saved checklist, and an Operator opened staff intake. Catalog creation, sign-in, logout and refresh regressions remained covered. |
| Capacity, receipts and persistence | Two different customers posted concurrently through Ocelot for the same tenant/window. Statuses were 201 and 409 window_taken. After restarting Queue and stopping Business, a matching booking retry returned the original 201 body and ETag. A changed payload returned 409. |
| Access and validation | Anonymous detail returned 401. Customer walk-in and Owner booking returned 403. Other-customer and other-tenant detail returned 404. A foreign customer lookup during walk-in returned 404. Unknown input fields and a misaligned window returned 400. The second tenant retained all 16 windows while the first tenant had a booking. |
| Browser layout | The six catalog views and four new intake views were inspected at four viewport sizes. Checks covered horizontal overflow, visible control bounds, center hit targets, entrance dimensions and normal/reduced motion. No page errors were reported. |

The persistent fixture was checked separately using the five README startup commands. All four backend readiness URLs and the React catalog returned 200. Both stored accounts signed in through Ocelot with the expected role and business. Each retrieved the configured UTC calendar with 16 available windows for the next date. Verification left that demo calendar available for the reviewer.
