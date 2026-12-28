# Working in Turnora AI

The owner approved Phase 7 outbox publishing, RabbitMQ, durable in-app updates and authenticated SignalR. Stop for review before committing Phase 7 or starting Phase 8. See the [delivery evidence](docs/codex-evidence/phase-07-realtime-notifications.md). See the [queue evidence](docs/codex-evidence/phase-06-queue.md).

After approval, use the [MVP scope](docs/12-MVP-Scope.md) and [roadmap](docs/10-DevelopmentRoadmap.md) to pick the smallest demonstrable slice. Surface changes to the booking promise, tenant boundary or MVP scope for owner review.

- Keep business rules in the owning service. Queue and Scheduling owns every visit transition and dispatch decision. Keep its domain independent of ASP.NET, EF, broker clients and wall-clock access.
- Take tenant and actor identity from validated credentials. Test every resource operation against a second business and a different customer in the same business.
- Change a domain aggregate, its version, the command receipt and outgoing events in one local transaction. Make consumers safe under redelivery. Keep each database and its migrations private to the service.
- Update API, event, schema and test documents in the same change as a contract decision. Preserve v1 readers for additive changes.
- Run the tests for the affected slice and record the command, actual result and limitations. Keep secrets, personal data, machine-specific paths and raw tokens out of source and evidence.
- Log significant Codex contributions using the [evidence guide](docs/codex-evidence/README.md). Distinguish proposed behavior from verified behavior. Keep optional integrations off the mandatory execution path.
