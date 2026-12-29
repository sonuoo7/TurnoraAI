# Working in Turnora AI

## Scope and approvals

The owner manually tested, approved, committed and pushed Phase 7 (`60450b0`). See the [delivery evidence](docs/codex-evidence/phase-07-realtime-notifications.md) and [queue evidence](docs/codex-evidence/phase-06-queue.md). Phase 8 is authorized only for the original days 21–24 scope: customer and operator UX, error recovery, health and readiness, structured logs, observability and local deployment. Stop for owner review before a commit or Phase 9.

- Read the [MVP scope](docs/12-MVP-Scope.md), [roadmap](docs/10-DevelopmentRoadmap.md), relevant contracts and latest evidence. Choose the smallest demonstrable change within the approved phase. Obtain owner approval before changing scope, tenant boundaries, booking or dispatch rules.
- Inspect Git status, the latest commit and relevant diffs before editing. Preserve existing work, unrelated files, running demos and their data. Never automatically stage, commit, push, force-push or reset. Stop after each phase with results, limitations and suggested commit commands scoped to the intended files. Wait for explicit approval before the next phase.

## Budget and local operation

- **₹0 additional expenditure** across development, testing, AI, maps, mobile, infrastructure and hosting. Prefer free, open-source tools. No subscriptions, paid API credits, billing activation, domain purchases or card-dependent trials. Any expense requires explicit advance owner approval.
- Keep a complete local demo independent of paid services. Evaluate public hosting only when needed. Verify current free-tier limits, persistence, restart recovery and security before selection. Reject billing requirements. Obtain separate approval before deploying, submitting or publishing externally.
- Preserve native Windows startup and [catalog-demo.ps1](scripts/catalog-demo.ps1). Keep PowerShell 7 commands runnable via `pwsh -File` from Windows PowerShell 5.1. Docker is optional for native development. Document reproducible startup and keep broker-backed integration tests runnable with local RabbitMQ or an approved free alternative. Obtain approval before installing system-level dependencies.

## Stack and service boundaries

- Use .NET 9 SDK **9.0.321**, ASP.NET Core Web API, EF Core SQLite, Ocelot, JWT, RabbitMQ, SignalR, Serilog, OpenTelemetry, React with TypeScript, Docker Compose, xUnit, Playwright and GitHub. Reuse existing libraries. Seek approval for framework changes or new dependencies and justify the need.
- Follow Clean Architecture, SOLID and separation of concerns. Use clear names, meaningful exceptions, dependency injection and asynchronous I/O with cancellation propagated through each call. Avoid duplicated rules, N+1 reads, unnecessary queries, premature optimization and abstractions the demo does not need.
- Keep business rules in the owning service. Queue and Scheduling owns every visit transition and dispatch decision. Keep its domain independent of ASP.NET, EF, broker clients and wall-clock access.
- Preserve one counter per business, one reservation per 30-minute arrival window and one open visit per customer per business. Staff confirm physical check-in. Dispatch the lowest committed check-in sequence at an idle counter in one atomic command. A reservation confers no priority or guaranteed service start. Preserve version guards, snapshots and legal transitions.

## Security, persistence and delivery

- Take tenant and actor identity from validated credentials. Test every resource operation against a second business and a different customer in the same business.
- Authenticate protected routes at Ocelot and the owning service. Verify membership, role and resource ownership server-side. Treat the business ID at sign-in as a membership request. Never trust a client-selected tenant, role, subject or hub group. Preserve JWT validation, live session checks, rotating refresh tokens, replay detection and logout. Validate all requests and versioned events.
- Keep passwords, connection secrets, API keys and signing keys out of Git. Use ignored local configuration or restricted secret files. Exclude sensitive bodies, query strings, customer information and raw credentials from errors, logs, traces, metrics and screenshots.
- Change a domain aggregate, its version, the command receipt and outgoing events in one local transaction. Make consumers safe under redelivery. Keep each database and its migrations private to the service.
- Keep visit history in that transaction. Preserve scoped idempotency keys, payload matching, optimistic preconditions and receipt replay. Keep EF migrations, constraints, backup and recovery service-local. Never join, write or migrate another service's database.
- Publish persistent RabbitMQ messages with mandatory routing. Mark outbox rows sent only after a positive publisher confirm and no unroutable return. Preserve event IDs across retries and restarts. Commit each notice and durable inbox marker together before acknowledgement. Confirm retry or parking copies before acknowledging originals. Handle duplicates and reordered events without regressing visit state.

## Web experience

- Use the existing design system, clear dashboards and role-specific navigation. Support keyboards, visible focus, accessible feedback and reduced motion. Use purposeful transitions, hover and press feedback, skeletons, empty states, success messages, actionable errors and retries. Avoid layout shifts and redundant refreshes.
- Guard duplicate actions and reuse the same command key for an unchanged retry. Use authorized SignalR hints to coalesce authenticated HTTP reads. Reconcile on reconnect and preserve polling during outages. Keep customer data separate from staff controls.

## Validation and handover

- Update API, event, schema and test documents in the same change as a contract decision. Preserve v1 readers for additive changes.
- Preserve all regression tests. Add unit and integration tests for new behavior. In every development phase, run the affected tests, .NET Release build, regression suite, relevant frontend lint and production build, and Playwright through Ocelot in Microsoft Edge or another documented browser. Exercise authentication, tenant isolation, concurrency, failure and recovery.
- Check keyboard access, reduced motion and layout at **1440, 1280, 768 and 390 px**. Capture representative redacted screenshots. Record actual commands, results and limitations. Keep secrets, personal data, machine-specific paths and raw tokens out of source and evidence.
- Record passed, failed, skipped and unexecuted checks and unresolved blockers. Distinguish controlled transports from real RabbitMQ and Compose configuration validation from container execution. Never report a pass without execution evidence.
- Keep [README](README.md) startup and test commands accurate. Maintain [HLD](docs/03-HLD.md), [LLD](docs/04-LLD.md), [database design](docs/05-DatabaseDesign.md), [API](docs/06-APIContracts.md), [events](docs/07-EventContracts.md), [security](docs/08-SecurityArchitecture.md) and [test strategy](docs/09-TestingStrategy.md). Record significant [architecture decisions](docs/11-ArchitectureDecisions.md) and phase evidence under `docs/codex-evidence/`.
- Log significant Codex contributions using the [evidence guide](docs/codex-evidence/README.md). Distinguish proposed behavior from verified behavior. Keep optional integrations off the mandatory execution path.

## Proposed extensions only

Phases 11–16 each require explicit owner approval. They are outside the ten-phase MVP. If authorized, follow these constraints.

- **Mobile:** Use .NET MAUI for Android and iOS with MVVM and CommunityToolkit.Mvvm where appropriate. Reuse Ocelot, HTTP contracts, JWT and refresh behavior. Keep credentials in SecureStorage. Cover booking, preparation checklists, tracking and notifications with loading, offline and retry states. Supply an installable Android APK for the demo without app-store fees.
- **AI:** Prefer local Ollama with suitable open-weight models. Scope retrieval to owner-approved tenant content, cite sources and label AI recommendations and wait estimates. Preserve the stored checklist and deterministic estimates on failure. Give models no authority over bookings, check-in, dispatch or queue order.
- **Location and check-in:** Use OpenStreetMap or another permitted zero-cost source under its licensing, attribution and usage rules. Prefer open-source QR libraries. Maps, QR scans and push notifications must respect existing authorization and staff check-in rules.
