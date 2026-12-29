# Turnora AI

Turnora AI helps a small service business answer three customer questions before the counter gets busy. What should I bring? When should I arrive? How many checked-in customers are ahead of me?

## Project constraints

The hackathon budget is **₹0 in additional spending** for development, testing, AI, maps, mobile, infrastructure and hosting. Keep the full demo runnable locally without paid APIs, subscriptions, billing activation, purchased domains or trials that require a card. Any expense or external deployment requires advance owner approval.

Native Windows startup uses [catalog-demo.ps1](scripts/catalog-demo.ps1) and PowerShell 7. From Windows PowerShell 5.1, invoke it with `pwsh -File`. Docker is optional for native startup. Use a local RabbitMQ instance to demonstrate durable delivery and live updates.

The [roadmap](docs/10-DevelopmentRoadmap.md) separates the ten-phase MVP from proposed extensions. Each extension requires its own approval. See [AGENTS.md](AGENTS.md) for engineering and review rules.

## Delivery status

The owner manually tested, approved, committed and pushed Phase 7 (`60450b0`). Phase 8 is authorized for the original days 21–24 scope only.

**Phase 8** is ready for owner review. Customers can take the selected service and preparation list into booking, recover from unavailable windows and follow progress through recent updates. The board shows counter availability and queue counts. See [native and Compose startup](#phase-8-local-demo) and [test results, screenshots and trace](docs/codex-evidence/phase-08-observability-deployment.md).

**Phase 7** adds live operator and customer refresh, a customer inbox and RabbitMQ recovery. [Run the live stack](#phase-7-local-startup) · [Validation and screenshots](docs/codex-evidence/phase-07-realtime-notifications.md)

**Phase 6** adds a staff queue board and customer tracking to the signed-in catalog. The first physically checked-in customer starts service when staff choose **Call next and start service** at an available counter. [Phase 6 validation](docs/codex-evidence/phase-06-queue.md)

The [landing page](http://localhost:5173/) links to [tenant sign-in](http://localhost:5173/catalog). The catalog includes searchable service cards, expected duration and a preparation checklist for each service. Owners also see catalog totals and a creation form. The [screen gallery](docs/codex-evidence/phase-04-business.md#screen-gallery) shows all six screens at desktop, laptop, tablet and mobile sizes.

## Local startup

### Windows demo with persistent Owner and Customer accounts

From the repository root, build the Debug solution and install the web dependencies once. The demo helper uses PowerShell 7 on Windows and generates a dedicated business UUID, independent random passwords and a signing key. The account fixture uses Windows user-bound credential encryption. Its databases and keys are under the ignored `secrets/catalog-demo/` directory. Run the helper as the same Windows user each time.

```powershell
dotnet build Turnora.slnx
npm.cmd ci --prefix src/Web/Turnora.Web
pwsh -File ./scripts/catalog-demo.ps1 Init
```

Run each line in its own PowerShell terminal at the repository root.

```powershell
pwsh -File ./scripts/catalog-demo.ps1 Identity
pwsh -File ./scripts/catalog-demo.ps1 Business
pwsh -File ./scripts/catalog-demo.ps1 Queue
pwsh -File ./scripts/catalog-demo.ps1 Gateway
pwsh -File ./scripts/catalog-demo.ps1 Web
```

Once the hosts are ready, run the following in another terminal. Registration verifies the Customer profile through Ocelot. The credentials command displays both passwords and their shared UUID on your terminal. Subsequent runs reuse the same accounts.

```powershell
pwsh -File ./scripts/catalog-demo.ps1 RegisterCustomer
pwsh -File ./scripts/catalog-demo.ps1 Credentials
```

Open the [visit guide](http://localhost:5173/) or [catalog sign-in](http://localhost:5173/catalog). Use the Owner account to create an offering, then sign out and use the Customer account to open its checklist. Startup commands for the other foundation hosts appear below.

Use .NET SDK 9.0.321 with a compatible ASP.NET Core 9 runtime, Node 24 and npm. Docker with Compose v2 is optional for the local RabbitMQ instance. Run commands from the repository root unless indicated.

```sh
dotnet restore Turnora.slnx
dotnet build Turnora.slnx --no-restore
dotnet test Turnora.slnx --no-build
```

For the catalog and intake demo, run Identity, Business, Queue, Gateway and Web in five terminals. Follow the key and business profile setup below on first startup. The other hosts in the table are independent.

| Host | Local port | Command |
| --- | --- | --- |
| Gateway | 5000 | `dotnet run --project src/Gateway/Turnora.Gateway --launch-profile http` |
| Identity | 5001 | `dotnet run --project src/Services/Identity/Turnora.Identity.Api --launch-profile http` |
| Business | 5002 | `dotnet run --project src/Services/Business/Turnora.Business.Api --launch-profile http` |
| Queue and Scheduling | 5003 | `dotnet run --project src/Services/Queue/Turnora.Queue.Api --launch-profile http` |
| Notification | 5004 | `dotnet run --project src/Services/Notification/Turnora.Notification.Api --launch-profile http` |
| Intelligence (optional) | 5005 | `dotnet run --project src/Services/Intelligence/Turnora.Intelligence.Api --launch-profile http` |
| Web | 5173 | `npm run dev` from the web directory |

```sh
cd src/Web/Turnora.Web
npm ci
npm run lint
npm run build
npm run dev
```

Open [the visit guide](http://localhost:5173). Each backend host has `/health/live`, `/health/ready` and a development OpenAPI document. Identity readiness checks its signing configuration, database and migration state. Gateway readiness describes the gateway process. [Identity OpenAPI](http://localhost:5001/openapi/v1.json)

With Identity and the gateway running, compare [direct readiness](http://localhost:5001/health/ready) with [proxied readiness](http://localhost:5000/dev/services/identity/health/ready). The same development-only route accepts business, queue, notification or intelligence and either probe. Development CORS allows GET from `http://localhost:5173`. Keep the native HTTP profiles on loopback. The target end-to-end architecture uses a single HTTPS origin.

### Identity and gateway setup

Use PowerShell 7 from the repository root. In the **Identity terminal**, create a local RSA key pair once. Keep the private file in a directory accessible only to your account. The example uses the current user's local application data.

```powershell
$keyDir = Join-Path $env:LOCALAPPDATA 'TurnoraAI/identity-keys'
[IO.Directory]::CreateDirectory($keyDir) | Out-Null
$env:Jwt__PrivateKeyPath = Join-Path $keyDir 'private.pem'
$env:Jwt__PublicKeyPath = Join-Path $keyDir 'public.pem'
if (!(Test-Path $env:Jwt__PrivateKeyPath) -and !(Test-Path $env:Jwt__PublicKeyPath)) {
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    try {
        [IO.File]::WriteAllText($env:Jwt__PrivateKeyPath, $rsa.ExportPkcs8PrivateKeyPem())
        [IO.File]::WriteAllText($env:Jwt__PublicKeyPath, $rsa.ExportSubjectPublicKeyInfoPem())
    } finally { $rsa.Dispose() }
}
```

For first startup, supply a stable business UUID, an owner email, and a 12–128 character password. Use the same UUID for that business on later runs. Identity applies its migration automatically. The default database is `identity.db` in the host working directory. Override it with `ConnectionStrings__Identity` to select a private absolute database path.

```powershell
$env:Identity__Bootstrap__0__BusinessId = Read-Host 'Business UUID'
$env:Identity__Bootstrap__0__Email = Read-Host 'Owner email'
$env:Identity__Bootstrap__0__Password = Read-Host 'Owner password' -MaskInput
$env:Identity__Bootstrap__0__Role = 'Owner'
dotnet run --project src/Services/Identity/Turnora.Identity.Api --launch-profile http
```

After the first boot, remove the four bootstrap variables from the Identity terminal or start a fresh terminal with just the two key paths. Staff accounts persist. Additional numbered entries support provisioning another business owner or an Operator with a distinct email. Matching entries are safe to repeat. A conflicting membership stops startup.

In a **separate gateway terminal** set the public key path and start Ocelot.

```powershell
$env:Jwt__PublicKeyPath = Join-Path $env:LOCALAPPDATA 'TurnoraAI/identity-keys/public.pem'
dotnet run --project src/Gateway/Turnora.Gateway --launch-profile http
```

Use `POST /api/v1/auth/token` at port 5000 with JSON fields `login` (email), `password` and `businessId`. Send the returned access token in the Authorization bearer header. An owner can register a customer with email and password. Keep token responses in memory and use synthetic credentials on local HTTP. Full endpoint descriptions and failure codes appear in the [API contracts](docs/06-APIContracts.md).

### Run the signed-in catalog

In a **Business terminal** at the repository root, point Business at the same public key as Gateway. On first startup, supply the exact business UUID provisioned at Identity and the business's display name. These are trusted local configuration values. Business applies its migration and stores the profile in its own `business.db`. For another tenant, add entries with index 1, 2, and so on. Later starts can omit the profile entries.

```powershell
$env:Jwt__PublicKeyPath = Join-Path $env:LOCALAPPDATA 'TurnoraAI/identity-keys/public.pem'
$env:Business__Profiles__0__BusinessId = Read-Host 'Business UUID used at Identity'
$env:Business__Profiles__0__DisplayName = Read-Host 'Business display name'
dotnet run --project src/Services/Business/Turnora.Business.Api --launch-profile http
```

Use `ConnectionStrings__Business` to override the private Business SQLite file. The default Identity URL for live session checks is `http://localhost:5001` and can be set with `Services__Identity`. Keep the two service databases and the signing private key separate.

In the **Web terminal** run the following commands from the repository root.

```powershell
cd src/Web/Turnora.Web
npm ci
npm run dev
```

Open the [signed-in catalog](http://localhost:5173/catalog) with the business UUID, email and password. The [visit guide](http://localhost:5173/) also links to the catalog. An owner can add a service and its ordered checklist. A customer account created through the existing owner-only Identity endpoint can sign in to view the same services. A page reload requires a new sign-in. Vite forwards relative API requests to the [gateway catalog endpoint](http://localhost:5000/api/v1/offerings), which requires a bearer token. Inspect the direct [Business OpenAPI document](http://localhost:5002/openapi/v1.json) or [Business readiness](http://localhost:5002/health/ready).

### Use the Phase 5 calendar and intake screens

Sign in at [/catalog](http://localhost:5173/catalog). An Owner can create a service if the catalog is empty. A Customer chooses **My visit**, selects a service, date and available arrival window, then chooses **Book arrival**. Reopening My visit shows the stored confirmation and preparation checklist. Bookings reserve arrival only. For walk-in intake, an Owner or Operator opens **Walk-in intake**, selects the service and enters a present customer's UUID. Use a different customer without an open visit to demonstrate both paths. Customers can find their UUID on the My visit intake form or via authenticated GET /api/v1/auth/me. The owner-only registration example below can provision additional synthetic accounts.

The Queue helper provisions the demo tenant with a daily 09:00–17:00 UTC calendar. For a manually configured deployment, set the following variables in the Queue terminal before startup.

```powershell
$env:Jwt__PublicKeyPath = Join-Path $env:LOCALAPPDATA 'TurnoraAI/identity-keys/public.pem'
$env:Queue__Counters__0__BusinessId = Read-Host 'Business UUID used at Identity'
$env:Queue__Counters__0__Zone = 'UTC'
$env:Queue__Counters__0__Opens = '09:00'
$env:Queue__Counters__0__Closes = '17:00'
dotnet run --project src/Services/Queue/Turnora.Queue.Api --launch-profile http
```

Queue applies its own migration at startup. The optional ConnectionStrings__Queue setting selects its SQLite file. [Queue readiness](http://localhost:5003/health/ready) · [Queue development OpenAPI](http://localhost:5003/openapi/v1.json) · [Phase 5 verification](docs/codex-evidence/phase-05-intake.md)

### Operate the Phase 6 queue

Start the five local hosts listed above. If a previous demo is running on ports 5000–5003 and 5173, stop it from its terminals before starting the new demo. The helper requires **PowerShell 7** (`pwsh`), which can be invoked from Windows PowerShell 5.1. To run the validated Release configuration, build with `dotnet build Turnora.slnx -c Release` and append `-Configuration Release` to the Identity, Business, Queue and Gateway helper commands. Queue automatically upgrades its own SQLite file.

1. An Owner or Operator opens **Queue board** in the catalog. Check in a booked customer during their arrival window, or use **Walk-in intake** for a present customer. Both receive the next token for that business.
2. The Customer opens **My visit** to see their token, number ahead and approximate wait. The open tracker and staff board refetch over authenticated HTTP on hints and every 15 seconds while visible. Both include manual refresh.
3. Staff call next at the idle counter and complete the active visit. Customers or staff may cancel a booked or waiting visit. Staff may close an unclaimed reservation as a no-show at or after its end. Closed visits appear on the board for the business-local day.

### Local customer fixture

For a local customer demonstration, register a synthetic customer through Ocelot after the owner has been provisioned. The following PowerShell commands prompt for credentials, keep the token in memory, and discard the temporary variables after registration. Then sign in at `/catalog` with the new customer account and the same business UUID.

```powershell
$api = 'http://localhost:5000/api/v1/auth'
$login = @{ businessId = Read-Host 'Business UUID'; login = Read-Host 'Owner email'; password = Read-Host 'Owner password' -MaskInput }
$pair = Invoke-RestMethod "$api/token" -Method Post -ContentType application/json -Body ($login | ConvertTo-Json)
$customer = @{ email = Read-Host 'Customer email'; password = Read-Host 'Customer password (12–128 characters)' -MaskInput }
$headers = @{ Authorization = "Bearer $($pair.accessToken)" }
try {
    Invoke-RestMethod "$api/register" -Method Post -Headers $headers -ContentType application/json -Body ($customer | ConvertTo-Json) | Out-Null
} finally {
    try { Invoke-RestMethod "$api/logout" -Method Post -Headers $headers | Out-Null }
    finally { Remove-Variable login,pair,customer,headers }
}
```

### Browser and live API test

Build the solution, run `npm ci` in the web directory, and keep test ports 15000–15004 and 15173 free. Use the [isolated RabbitMQ instructions](docs/codex-evidence/phase-07-realtime-notifications.md#reproduce) to include real delivery. The default run keeps the messaging workers disabled. Set `$env:TURNORA_TEST_CONFIGURATION = 'Release'` when testing a Release build. The test starts its own native hosts, creates temporary keys and databases, and removes the fixtures on exit. With Microsoft Edge installed, run from `src/Web/Turnora.Web` in PowerShell.

```powershell
$env:PLAYWRIGHT_CHANNEL = 'msedge'
npm run test:e2e
```

With Playwright's Chromium installed, omit the channel setting. The Edge scenario also covers walk-in intake, booking contention, cross-tenant and same-tenant subject isolation, and receipt replay after restarting Queue during a Business outage.

### Local RabbitMQ for notifications

Enable RabbitMQ for event delivery. Queue commands and status reads continue with the broker offline.

Copy `.env.example` to `.env`. Set a unique non-guest local username and generated password. Compose requires both. From the root run the following commands. Quiet validation avoids printing the resolved credentials.

```sh
docker compose config --quiet
docker compose up -d --wait rabbitmq
docker compose ps
```

For the default configuration, AMQP listens on loopback port 5672 and the [management UI](http://localhost:15672) on 15672. The named volume preserves broker state. Initial credentials apply when RabbitMQ initializes a fresh volume. The native application hosts and frontend can run independently of the broker.

### Phase 7 local startup

Use .NET SDK 9.0.321, Node 24, PowerShell 7 and a local RabbitMQ 4 instance. The Compose commands above start the broker alone. Use a fresh broker volume or a separate virtual host per environment. A shared default binding can deliver events from another local fixture. Use `RABBITMQ_PORT` and `RABBITMQ_UI_PORT` in the ignored .env to change only the host ports, and set `RabbitMQ__Port` in both native terminals to match. Use the existing demo only if you want its pending visits to generate notices.

From the root of a **fresh workspace**, prepare the native demo once. Keep keys and databases in the ignored fixture directory.

```powershell
dotnet restore Turnora.slnx
dotnet build Turnora.slnx -c Release --no-restore -m:1
npm.cmd ci --prefix src/Web/Turnora.Web
pwsh -File ./scripts/catalog-demo.ps1 Init
```

Run each of these in its own terminal.

```powershell
pwsh -File ./scripts/catalog-demo.ps1 Identity -Configuration Release
pwsh -File ./scripts/catalog-demo.ps1 Business -Configuration Release
pwsh -File ./scripts/catalog-demo.ps1 Gateway -Configuration Release
pwsh -File ./scripts/catalog-demo.ps1 Web
```

In **two more PowerShell 7 terminals**, set these process variables using the same local account you provisioned for the broker. Compose reads its own .env file. The native processes read environment variables.

```powershell
$env:RabbitMQ__Enabled = 'true'
$env:RabbitMQ__Host = '127.0.0.1'
$env:RabbitMQ__User = Read-Host 'AMQP username'
$env:RabbitMQ__Password = Read-Host 'AMQP password' -MaskInput
```

Start one service in each configured terminal.

```powershell
pwsh -File ./scripts/catalog-demo.ps1 Queue -Configuration Release
pwsh -File ./scripts/catalog-demo.ps1 Notification -Configuration Release
```

Run `pwsh -File ./scripts/catalog-demo.ps1 RegisterCustomer` after Identity and Gateway are ready. Use `pwsh -File ./scripts/catalog-demo.ps1 Credentials` privately to retrieve the synthetic accounts. Open [the web app](http://localhost:5173) in two separate browser contexts, create an offering as owner, reserve an arrival as customer, and open **Queue board** and **My visit**. At the arrival window check in, call next and complete. Expand **Recent visit updates**. Stop only the disposable Notification host to see the polling indicator, then start it again on the same database. For broker recovery stop and start the disposable broker, keeping the two service hosts running. Use `docker compose down` for local shutdown after testing.

Ocelot on 5000 proxies `GET /api/v1/notifications` and SignalR at `/hubs/v1/flow` to Notification on 5004. Negotiation uses POST and transport uses a WebSocket upgrade. A WebSocket failure falls back to authenticated HTTP. Configure `Web__Origin` identically on the gateway and Notification when changing the browser origin. Default is `http://localhost:5173`. Use TLS for external traffic. Keep query strings out of access logs. Notification requires the Identity public key, `Services__Identity` (default http://localhost:5001) and its own `ConnectionStrings__Notification`. The demo helper handles the key and SQLite path.

Queue and Notification share the **configuration names** under `RabbitMQ__`. Port, VirtualHost, Tls, Exchange, RoutingKey, Queue, PollMilliseconds and BatchSize default to 5672, /, false, turnora.events, queue.visit.changed.v1, notification.visit.v1, 500 and 32. The publisher and consumer default to disabled. Disabling consumption preserves existing HTTP functionality. Health checks are local to each host. Check `/health/broker` on 5003 and 5004 for AMQP, `/health/outbox` on 5003 for the oldest pending age in seconds and `/health/ready` for host/store availability. See [Phase 7 validation](docs/codex-evidence/phase-07-realtime-notifications.md) for the isolated live test commands and failure drills.

## Phase 8 local demo

### Native Windows

Use the [existing six-terminal walkthrough](#phase-7-local-startup) with .NET SDK 9.0.321, a local RabbitMQ 4 broker and synthetic accounts. From Windows PowerShell 5.1 run the helper through `pwsh -File`. Use a fresh workspace if another demo owns the Release files, databases or ports. Vite serves [the catalog](http://localhost:5173/catalog) and forwards API and hub traffic to Gateway on 5000. Identity, Business, Queue and Notification use 5001–5004. Windows loopback HTTP is the development profile.

For a traced run, start these **optional** local binaries from the repository root in separate terminals. Use an existing installation or an owner-approved portable distribution. The verified versions are Jaeger 2.23.0 and OpenTelemetry Collector 0.167.0. The default configuration binds to loopback.

```powershell
jaeger.exe --config=deploy/observability/jaeger.yaml
otelcol.exe --config=deploy/observability/collector.yaml
```

Before starting each of the five .NET processes, set the following in that terminal. Leave the endpoint unset for native use without export.

```powershell
$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://127.0.0.1:14328'
$env:OTEL_METRIC_EXPORT_INTERVAL = '5000'
```

Open [Jaeger](http://127.0.0.1:16688) and [metrics](http://127.0.0.1:19464/metrics). In Edge's Network panel read only X-Correlation-ID from a successful dispatch response. Wait for the notification, allow a few seconds for export, then run the following from the root.

```powershell
pwsh -File ./scripts/inspect-trace.ps1 -TraceId (Read-Host 'Dispatch correlation ID')
Invoke-RestMethod http://localhost:5003/health/details
Invoke-RestMethod http://localhost:5003/health/outbox
```

See [the captured trace](docs/codex-evidence/phase-08-dispatch.png). Compare /health/live and /health/ready on each host. If a store is unready, check the data directory, key paths and migrations. When only /health/broker fails on 5003 or 5004, restore the AMQP connection and watch oldestPendingSeconds fall. Keep the outbox intact.

### Optional local Compose stack

Use a free, already available Linux container engine with Compose v2 or later. The broker-only command remains separate. The complete overlay uses the project name below, separate private volumes, a dedicated owner and a temporary localhost certificate. Run from the root in a clean PowerShell 7 session. Unset conflicting DEMO_* and RABBITMQ_* environment overrides first. Restrict the ignored secrets/compose-demo folder to the demo user. Keep its files between starts. Rendering configuration without --quiet may print passwords.

```powershell
pwsh -File ./scripts/catalog-demo.ps1 Init -Compose
$stack = @('-p','turnora-phase8','--env-file','secrets/compose-demo/.env','-f','compose.yaml','-f','deploy/compose.phase8.yaml')
docker compose @stack config --quiet
docker compose @stack up --build -d --wait
docker compose @stack ps
pwsh -File ./scripts/catalog-demo.ps1 RegisterCustomer -Compose
pwsh -File ./scripts/catalog-demo.ps1 Credentials -Compose
```

Use [the same-origin demo](https://localhost:18080/catalog) on localhost. The helper trusts only the generated local certificate for that registration client. Inspect the certificate fingerprint against secrets/compose-demo/localhost.pem before accepting it in the disposable demo browser. No system certificate is installed. The demo certificate lasts 45 days. To replace it, stop this stack and move just the localhost certificate and its matching localhost-key.pem to a secure backup, then rerun Init -Compose. Keep the JWT keys and account fixture paired with the existing data.

The reverse proxy exposes the React build, /api/v1 and /hubs/v1/flow. No separate API ports are published. The local observability URLs match the native option. The broker defaults to loopback 35672 and its UI to 35673 for this fixture. Do not start both viewers on the same ports. Use `docker compose @stack down` to stop the isolated project while retaining named volumes. Use the same project and fixture to restart. Secrets in the environment are visible to local container administrators.

Docker was unavailable for the Phase 8 review. The overlay passed Compose configuration checks. Image pulls, builds and container startup still require an engine.

## Repository layout

```text
Turnora.slnx                    Backend and smoke-test projects
Directory.Build.props           Shared net9.0 compiler settings
global.json                     .NET 9 SDK selection
compose.yaml                    Local RabbitMQ, volume and health check
src/
  Gateway/Turnora.Gateway/      Ocelot Identity and Business routes, development probes
  Services/
    Identity/                   Api, Application, Domain, Infrastructure
    Business/                   Api, Application, Domain, Infrastructure
    Queue/                      Api, Application, Domain, Infrastructure
    Notification/               SQLite inbox, RabbitMQ consumer, notices and SignalR
    Intelligence/               Optional standalone API host
  BuildingBlocks/               Contracts, Messaging, Observability, Security
  Web/Turnora.Web/src/          components, pages, features, hooks, services, routes, types
tests/                          Turnora.Gateway.Tests and Turnora.Services.Tests
docs/                           Design baseline and Codex evidence
```

Serilog writes structured JSON to the console. Identity, Business and Queue each own their SQLite schema and migrations in Infrastructure. Notification owns its SQLite inbox and notice migrations. Contracts carries the versioned visit envelope and Messaging owns only AMQP connection, delivery and health primitives.

## Review guide

| Question | Documents |
| --- | --- |
| Whose problem are we solving, and what counts as success? | [Problem statement](docs/01-ProblemStatement.md) · [Requirements](docs/02-SRS.md) · [MVP boundary](docs/12-MVP-Scope.md) |
| Where do decisions and data live? | [High-level design](docs/03-HLD.md) · [Low-level design](docs/04-LLD.md) · [Database design](docs/05-DatabaseDesign.md) |
| How do components communicate and protect customers? | [API contracts](docs/06-APIContracts.md) · [Event contracts](docs/07-EventContracts.md) · [Security architecture](docs/08-SecurityArchitecture.md) |
| How will one developer deliver and verify it? | [Testing strategy](docs/09-TestingStrategy.md) · [Roadmap](docs/10-DevelopmentRoadmap.md) · [Decision record](docs/11-ArchitectureDecisions.md) |
| How should contributors work and record evidence? | [Agent guidance](AGENTS.md) · [Codex evidence](docs/codex-evidence/README.md) |

The approved stack uses React with TypeScript, Ocelot, ASP.NET Core on .NET 9, EF Core with a private SQLite database per service, JWT, RabbitMQ, SignalR, Docker Compose, Serilog and OpenTelemetry. Local Ollama and simulated MQTT remain optional and require separate approval.

Start review with the booking promise and dispatch rule. A booking reserves an arrival window. Once a customer checks in, the counter serves checked-in customers in arrival order. These choices determine the UI wording, transaction boundaries and acceptance tests.
