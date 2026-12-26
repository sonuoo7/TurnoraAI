# Turnora AI

Turnora AI helps a small service business answer three customer questions before the counter gets busy. What should I bring? When should I arrive? How many checked-in customers are ahead of me?

**Status** — Proposed design awaiting review. The 30-day solo build for GeeksforGeeks × OpenAI Build with Codex targets a local demonstration at an independent repair counter. The same workflow can serve a single-chair salon. All examples use fictitious customers.

## Review guide

| Question | Documents |
| --- | --- |
| Whose problem are we solving, and what counts as success? | [Problem statement](docs/01-ProblemStatement.md) · [Requirements](docs/02-SRS.md) · [MVP boundary](docs/12-MVP-Scope.md) |
| Where do decisions and data live? | [High-level design](docs/03-HLD.md) · [Low-level design](docs/04-LLD.md) · [Database design](docs/05-DatabaseDesign.md) |
| How do components communicate and protect customers? | [API contracts](docs/06-APIContracts.md) · [Event contracts](docs/07-EventContracts.md) · [Security architecture](docs/08-SecurityArchitecture.md) |
| How will one developer deliver and verify it? | [Testing strategy](docs/09-TestingStrategy.md) · [Roadmap](docs/10-DevelopmentRoadmap.md) · [Decision record](docs/11-ArchitectureDecisions.md) |
| How should contributors work and record evidence? | [Agent guidance](AGENTS.md) · [Codex evidence](docs/codex-evidence/README.md) |

The proposed stack is React with TypeScript, Ocelot, ASP.NET Core on .NET 10, EF Core with a private SQLite database per service, JWT, RabbitMQ, SignalR, Docker Compose, Serilog and OpenTelemetry. The core demonstration runs on one machine with zero paid APIs or hosted infrastructure. Local Ollama and simulated MQTT are separate stretch goals.

Start review with the booking promise and dispatch rule. A booking reserves an arrival window. Once a customer checks in, the counter serves checked-in customers in arrival order. These choices determine the UI wording, transaction boundaries and acceptance tests.
