# Phase 4 · Business and authenticated service catalog

**Complete for the local hackathon demonstration.** A business owner created three offerings through the browser. After restarting Business on the same SQLite file, a customer signed in through Ocelot and opened the persisted checklist. A second business saw an empty catalog. Phase 5 awaits explicit owner approval.

## Screen gallery

Each link opens a full-page capture taken by Microsoft Edge at the indicated viewport. The test created its own keys, identities, businesses and offerings. Sign-in was captured before credentials were entered. The branded stationery is an illustration. Service data, counts and durations shown in the workspace came from the live Business API.

| Screen | Desktop 1440 × 900 | Laptop 1280 × 800 | Tablet 768 × 1024 | Mobile 390 × 844 |
| --- | --- | --- | --- | --- |
| Landing | [PNG](phase-04-screens/landing-1440.png) | [PNG](phase-04-screens/landing-1280.png) | [PNG](phase-04-screens/landing-768.png) | [PNG](phase-04-screens/landing-390.png) |
| Tenant sign-in | [PNG](phase-04-screens/signin-1440.png) | [PNG](phase-04-screens/signin-1280.png) | [PNG](phase-04-screens/signin-768.png) | [PNG](phase-04-screens/signin-390.png) |
| Owner workspace | [PNG](phase-04-screens/owner-1440.png) | [PNG](phase-04-screens/owner-1280.png) | [PNG](phase-04-screens/owner-768.png) | [PNG](phase-04-screens/owner-390.png) |
| Customer catalog | [PNG](phase-04-screens/customer-1440.png) | [PNG](phase-04-screens/customer-1280.png) | [PNG](phase-04-screens/customer-768.png) | [PNG](phase-04-screens/customer-390.png) |
| Offering creation | [PNG](phase-04-screens/create-1440.png) | [PNG](phase-04-screens/create-1280.png) | [PNG](phase-04-screens/create-768.png) | [PNG](phase-04-screens/create-390.png) |
| Service details and checklist | [PNG](phase-04-screens/detail-1440.png) | [PNG](phase-04-screens/detail-1280.png) | [PNG](phase-04-screens/detail-768.png) | [PNG](phase-04-screens/detail-390.png) |

![Six Phase 4 screens on desktop](phase-04-screens/previews/screens-1440.jpg)

## Implementation and file inventory

| Area | Files and responsibility |
| --- | --- |
| Business Domain and Application | OfferingDetails.cs validates name, duration and ordered checklist. Catalog.cs defines the tenant-scoped use cases, responses and storage port. |
| Business Infrastructure | BusinessDb.cs, CatalogStore.cs and the InitialBusiness migration, designer and model snapshot. Businesses, Offerings and CommandReceipts live in a private database. The offering and successful response receipt commit atomically. |
| Business API and gateway | BusinessHosting.cs, CatalogEndpoints.cs and Program.cs wire validation, profile provisioning, live Identity checks and readiness. Ocelot exposes GET /api/v1/business, GET /api/v1/offerings and owner-only POST /api/v1/offerings. GET /internal/v1/offerings/{offeringId} stays service-local. BearerOpenApi.cs supplies security metadata to Identity and Business. |
| React routes and session | main.tsx selects the public guide or catalog. catalogSession.ts uses same-origin gateway requests, in-memory tokens and serialized rotation. vite.config.ts forwards /api/v1. The public and authenticated routes remain / and /catalog. |
| Redesigned views | LandingPage.tsx and VisitPreview.tsx provide the public guide and decorative paper illustration. CatalogPage.tsx handles validation, sign-in and catalog hydration. CatalogWorkspace.tsx contains the owner/customer views, search, editor and service details. Interface.tsx shares brand, icons, fields, notices and skip navigation. styles.css supplies the light theme, responsive navigation, focus treatment, card grids and reduced-motion behavior. |
| Tests and tooling | BusinessCatalogTests.cs, HealthTests.cs, playwright.config.ts and e2e/catalog.spec.ts. The frontend package manifest and lockfile contain the browser test tooling. The redesign added no UI runtime package. |
| Documentation | README.md includes all four local startup commands, URLs, owner bootstrap, customer registration and the disposable test fixture. Architecture, API, database, security, testing, decision and roadmap documents describe the slice. This report and the gallery record delivery evidence. |

## Actual validation

| Command or exercise | Result |
| --- | --- |
| dotnet --version | 9.0.321 |
| dotnet build Turnora.slnx --no-restore -m:1 --disable-build-servers -v:q | Succeeded with zero warnings and zero errors. |
| dotnet test Turnora.slnx --no-build -m:1 --verbosity quiet | 44 passed, zero failed or skipped. Gateway 8, services 36. Includes all 32 Phase 2 and 3 cases. VSTest reported its existing artifact-directory fallback. |
| npm run build | TypeScript and Vite succeeded. |
| npm run lint | ESLint exited successfully. |
| PLAYWRIGHT_CHANNEL=msedge with npm run test:e2e | One complete multistep scenario passed. Final animated UI runner time 43.4 seconds. Native Identity, Business and Ocelot, Vite and Edge ran locally. No Docker dependency. |
| Visual review | Inspected six rendered screens at four sizes. All 24 combinations passed horizontal overflow, control boundary and control-center hit-target checks. Reviewed final captures for text, spacing, responsive navigation, checklist readability and clipping. No browser page errors observed. |

An earlier Edge run identified a checklist assertion that could not distinguish its number from the instruction text. The rendered item now separates its decorative ordinal and instruction. The final browser run passed with that exact-text assertion in place.

## Acceptance checklist

- [x] Tenant-bound access and two-business isolation. Anonymous gateway read returned 401, a customer write returned 403, and the internal lookup was unreachable through Ocelot.
- [x] Signed-in owner created real offerings with validated durations and ordered instructions. Owner summary counts and average duration were calculated from those offerings.
- [x] Same-key concurrent writes produced one offering in SQLite integration tests. Live replay returned the same 201 representation and changing the payload returned 409.
- [x] Existing Identity suite verified rotation, replay, logout and lockout. Edge observed an actual successful refresh during creation, signed out, changed users, and verified that a reload requires sign-in. Business integration tests rejected access after logout.
- [x] A Business restart without profile bootstrap recovered the same offerings and checklist from disk. Identity unavailability was tested to fail closed before mutation.
- [x] Tenant sign-in, wrong-password feedback, inline field errors, disabled pending actions, successful save notice, empty catalog, search with no matches and keyboard access to service details were exercised. The browser test briefly delayed real requests to observe pending states.
- [x] Desktop sidebar becomes compact navigation on smaller screens. All four requested viewport sizes have full-page screenshot evidence.
- [x] No Phase 5 scheduling or intake functionality was started. The owner authorized a local Phase 4 commit.

## Scope and operating limits

The v1 offering fields are name, expected duration and checklist. Pricing and descriptions require a future contract decision. Catalog reads and writes depend on a successful live session check at Identity. Browser credentials last for the tab session and are cleared by reload. Local testing used synthetic accounts over loopback HTTP. Production TLS, a production deployment and assistive-technology certification are outside this validation. There are no known blocking defects for the Phase 4 acceptance criteria.

Use the [local startup and fixture instructions](../../README.md) to reproduce the demonstration. The end-to-end test requires free ports 5000, 5001, 5002 and 5173 and cleans up its temporary hosts, keys and databases.

## Animation and demo fixture verification

The existing React views use CSS entrance and interaction transitions, a one-shot intersection observer for the guide, and a cancellable animation frame counter for live catalog totals. The desktop sidebar can collapse, the native service sort control orders by name or duration, and Cancel on an edited service opens a keyboard-accessible discard dialog. Reduced motion bypasses the entrance animations and count-up. No animation dependency was added.

On SDK 9.0.321 the backend build reported zero warnings and errors. All 44 backend tests passed. The web production build and ESLint passed. The final Edge test passed in 43.4 seconds, including both user roles, all four viewport sizes, normal and reduced-motion CSS on all six screens, stable entrance element dimensions, viewport boundaries, control hit targets, keyboard focus restoration after Escape, service sorting and the API-backed counter. These geometry assertions measure the tested elements and do not constitute a page-wide CLS benchmark. The gallery contains the 24 refreshed captures.

The persistent Windows demo fixture was independently initialized and exercised against the four local hosts. Identity, Business, Gateway and the React catalog returned HTTP 200 on their readiness or page URLs. Owner login, owner-authorized Customer registration and a Customer login and profile check succeeded through Ocelot. The README documents how to start the hosts and retrieve credentials using the current Windows account.
