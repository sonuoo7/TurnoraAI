# Codex contribution evidence

Use this directory to document how the solo developer used Codex during the GeeksforGeeks × OpenAI Build with Codex project. Entries should let a reviewer connect a request to an artifact, an engineering decision and an observed result.

| Milestone | Contribution | Inspectable artifact | Verification status |
| --- | --- | --- | --- |
| Design review | Codex drafted the service boundaries, scheduling rule, contracts, failure recovery and acceptance plan from the owner's brief. | [Architecture decisions](../11-ArchitectureDecisions.md), [queue design](../04-LLD.md), [test scenarios](../09-TestingStrategy.md) | Design proposal awaiting owner review. Runtime validation is pending implementation. |
| Phase 2 foundation | Codex scaffolded service hosts, shared projects, frontend, broker configuration and smoke tests. | [Steps, commands and actual results](phase-02-foundation.md) | Frontend built, linted and served. The .NET 9 build and all 16 backend tests passed. Compose validation requires Docker. |

Phase 3 implements Identity and gateway authentication. The [Identity evidence](phase-03-identity.md) records the migration, 32 passing tests and native gateway verification.

Phase 4 delivers the Business service and signed-in catalog UI. [Business and browser validation](phase-04-business.md)

The final Phase 4 review includes 44 passing .NET tests, a passing Edge scenario and [24 screenshots across six screens](phase-04-business.md#screen-gallery).

For later entries, record date, task or short prompt excerpt, Codex contribution, what the developer accepted or changed, revision or artifact path, actual verification command and result, and remaining limitations. Attach a redacted screenshot or trace only when it demonstrates the claim. Use relative links. Omit credentials, tokens, private customer data and raw chat exports containing sensitive information.

A booking-race entry, for example, should identify the two simultaneous requests, the observed response counts and the committed rows. Record the result after running the test. Keep competition submission materials local until the owner authorizes sharing.

[Phase 6 queue operations](phase-06-queue.md) records the HTTP board, customer tracking and transition validation.

[Phase 5 calendar and intake](phase-05-intake.md) records the booking and walk-in verification and links to the new screen captures.

[Phase 7 live delivery](phase-07-realtime-notifications.md) covers transactional delivery, durable customer notices, authorized hub groups, Edge recovery and responsive screenshots.

[Phase 8 local observability and deployment](phase-08-observability-deployment.md) records the Edge walkthrough, real broker interruption, database health, correlated errors, 73 backend passes, responsive gallery and a captured Ocelot-to-Notification trace. Compose runtime verification is open.
