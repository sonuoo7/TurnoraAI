# Turnora AI

Turnora AI helps a small service business answer three customer questions before the counter gets busy. What should I bring? When should I arrive? How many checked-in customers are ahead of me?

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

Use a stable .NET 9 SDK with an up-to-date ASP.NET Core 9 runtime, Node 24 and npm. Docker with Compose v2 is optional for the local RabbitMQ instance. Run commands from the repository root unless indicated.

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
2. The Customer opens **My visit** to see their token, number ahead and approximate wait. The open tracker and staff board refresh via authenticated HTTP every 15 seconds while visible, and offer a manual refresh.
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

Build the solution, run `npm ci` in the web directory, and keep test ports 15000–15003 and 15173 free. Set `$env:TURNORA_TEST_CONFIGURATION = 'Release'` when testing a Release build. The test starts its own native hosts, creates temporary keys and databases, and removes the fixtures on exit. With Microsoft Edge installed, run from `src/Web/Turnora.Web` in PowerShell.

```powershell
$env:PLAYWRIGHT_CHANNEL = 'msedge'
npm run test:e2e
```

With Playwright's Chromium installed, omit the channel setting. The Edge scenario also covers walk-in intake, booking contention, cross-tenant and same-tenant subject isolation, and receipt replay after restarting Queue during a Business outage.

### Optional local broker

The Phase 4 catalog runs natively with SQLite and works without a broker. For the optional messaging foundation, use the Compose instructions below.

Copy `.env.example` to `.env`. Set a unique non-guest local username and generated password. Compose requires both. From the root run the following commands. Quiet validation avoids printing the resolved credentials.

```sh
docker compose config --quiet
docker compose up -d --wait rabbitmq
docker compose ps
docker compose down
```

AMQP listens on loopback port 5672 and the [management UI](http://localhost:15672) on 15672. The named volume preserves broker state. Initial credentials apply when RabbitMQ initializes a fresh volume. The native application hosts and frontend can run independently of the broker.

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
    Notification/               Lightweight API host
    Intelligence/               Optional standalone API host
  BuildingBlocks/               Contracts, Messaging, Observability, Security
  Web/Turnora.Web/src/          components, pages, features, hooks, services, routes, types
tests/                          Turnora.Gateway.Tests and Turnora.Services.Tests
docs/                           Design baseline and Codex evidence
```

Serilog writes structured JSON to the console. Identity, Business and Queue each own their SQLite schema and migrations in Infrastructure. Contracts and Messaging are reserved for later cross-service integration.

## Review guide

| Question | Documents |
| --- | --- |
| Whose problem are we solving, and what counts as success? | [Problem statement](docs/01-ProblemStatement.md) · [Requirements](docs/02-SRS.md) · [MVP boundary](docs/12-MVP-Scope.md) |
| Where do decisions and data live? | [High-level design](docs/03-HLD.md) · [Low-level design](docs/04-LLD.md) · [Database design](docs/05-DatabaseDesign.md) |
| How do components communicate and protect customers? | [API contracts](docs/06-APIContracts.md) · [Event contracts](docs/07-EventContracts.md) · [Security architecture](docs/08-SecurityArchitecture.md) |
| How will one developer deliver and verify it? | [Testing strategy](docs/09-TestingStrategy.md) · [Roadmap](docs/10-DevelopmentRoadmap.md) · [Decision record](docs/11-ArchitectureDecisions.md) |
| How should contributors work and record evidence? | [Agent guidance](AGENTS.md) · [Codex evidence](docs/codex-evidence/README.md) |

The proposed stack is React with TypeScript, Ocelot, ASP.NET Core on .NET 9, EF Core with a private SQLite database per service, JWT, RabbitMQ, SignalR, Docker Compose, Serilog and OpenTelemetry. The core demonstration runs on one machine with zero paid APIs or hosted infrastructure. Local Ollama and simulated MQTT are separate stretch goals.

Start review with the booking promise and dispatch rule. A booking reserves an arrival window. Once a customer checks in, the counter serves checked-in customers in arrival order. These choices determine the UI wording, transaction boundaries and acceptance tests.
