# Phase 2 · Microservices foundation

**Owner request.** Scaffold the approved architecture, native development environment, local RabbitMQ, static frontend and initial tests. Stop after validation. The initial working tree on main was clean and contained only the design documents and contributor guidance.

**Contribution.** Codex read the repository baseline, checked the toolchain and listeners, proposed the implementation plan, authored the files below, installed project-local frontend packages and ran the available checks. Model: GPT-6 (Codex). Reasoning effort: developer to complete.

## Original scaffold and decision record

| Artifact | Implementation decision |
| --- | --- |
| [Solution](../../Turnora.slnx), global.json, Directory.Build.props | SDK-supported XML solution. All projects inherit net10.0, nullable reference types and implicit usings. SDK selection accepts stable .NET 10 feature bands. |
| src/Services/{Identity,Business,Queue} | API composition roots reference Application and Infrastructure. Infrastructure references Application and owns the EF Core SQLite package. Application references Domain. Domain has no outward dependencies. Layer projects are intentionally small ahead of the first use cases. |
| src/Services/{Notification,Intelligence} | One API host each. Intelligence is independently startable, optional and has no inference dependency. No IoT project or domain workflows in this phase. |
| src/BuildingBlocks | Contracts and Messaging reserve assembly boundaries for future wire contracts and adapters. Observability supplies structured Serilog output, process-level health, development OpenAPI and local-origin CORS. |
| src/Gateway | Ocelot 25.0.3 with two exact GET routes per downstream host. Native development is a loopback HTTP profile. Development-only proxy routes make local checks possible while preserving the designed internal probe boundary for deployment. |
| tests | Two xUnit projects boot the real entry points with ASP.NET Core test hosting. Cases cover live/ready bodies for all six hosts, gateway CORS and absence of development routes in Production. |
| src/Web/Turnora.Web | Vite, React, TypeScript, Tailwind, ESLint, dependency lockfile and responsive visit guide. The example ticket contains static sample data. |
| compose.yaml, .env.example, .gitignore, .editorconfig | Loopback RabbitMQ with persistent volume, required user-supplied credentials and container health check. Local secrets, database sidecars and generated artifacts are ignored. |
| README.md, AGENTS.md, docs/codex-evidence/README.md | Updated startup instructions, port map, repository layout, phase boundary and evidence index. Original numbered design documents are preserved. |

## Original verification before retargeting

| Command or check | Observed result |
| --- | --- |
| git status --short --branch and repository inventory | Clean main tracking origin/main before edits. Changes remain in the working tree. |
| dotnet --list-sdks | 9.0.314 and 9.0.321. SDK 10 was unavailable. |
| node --version and npm.cmd --version | v24.13.0 and 11.16.0. |
| docker --version and docker compose version | Docker executable unavailable. Compose syntax, image startup and broker health were not runtime-validated. |
| Active TCP listener inventory | No listener on 5000–5005, 5173, 5672 or 15672 at inspection. Requested port mapping retained. |
| dotnet restore Turnora.slnx | Exit 1 at SDK selection. NuGet restore did not start. |
| dotnet build Turnora.slnx --no-restore | Exit 1 at SDK selection. Backend compilation is unverified. |
| dotnet test Turnora.slnx --no-build | Exit 1 at SDK selection. No xUnit cases executed. Direct probes, gateway forwarding, native OpenAPI and CORS behavior await runtime verification. |
| dotnet sln <solution-path> list from outside the SDK-pinned directory | Installed SDK successfully enumerated all 20 projects. This check reads solution metadata. |
| XML/JSON inspection | All 24 ProjectReference paths resolved. The downstream ports in all 10 gateway routes matched the corresponding service launch profiles. NuGet registry confirmed the pinned Microsoft OpenAPI, MVC testing, SQLite provider and Ocelot versions exist. |
| npm.cmd install | First attempt hit sandbox DNS restrictions. Approved registry access succeeded. Updated ESLint to major 10 after the registry flagged major 9 as deprecated. Final npm audit summary at install reported zero known vulnerabilities. npm also reported an unapproved esbuild install script; the installed platform binary supported the successful build. |
| npm.cmd run build and npm.cmd run lint | Both exited 0 on the final dependency set. TypeScript checked successfully and Vite emitted HTML, CSS and JS in dist. |
| Vite createServer and HTTP GET on port 5173 | The landing HTML, entry module, page module and stylesheet each returned HTTP 200. Server closed after the check. Visual browser rendering was not tested. |
| git check-ignore and git diff --check | Representative secret, database sidecar, node_modules, dist and bin paths were ignored. Tracked edits passed the whitespace check. |

## Owner-approved .NET 9 retarget

The owner selected the available .NET 9 toolchain for Phase 2. All projects now inherit net9.0. The 9.0.3xx SDK constraint resolves to SDK 9.0.321 on this machine. ASP.NET Core OpenAPI and MVC testing, plus EF Core SQLite, use 9.0.23. Serilog.AspNetCore uses 9.0.0. The .NET 10 SDK results above document the original attempt.

Restore of all 20 projects succeeded with the public NuGet source. Native Business readiness, the same readiness request through Ocelot, and the gateway OpenAPI document returned HTTP 200. Both hosts were stopped after verification. Docker Compose validation remains pending because Docker is unavailable.

| .NET 9 verification command | Observed result |
| --- | --- |
| dotnet restore Turnora.slnx --source https://api.nuget.org/v3/index.json -m:1 | All projects restored with registry access. |
| dotnet build Turnora.slnx --no-restore -m:1 -v:q | Succeeded with zero warnings and zero errors. |
| dotnet test Turnora.slnx --no-build -m:1 | Passed all 6 gateway and 10 service tests. VSTest reported a fallback to a user-private temporary directory for artifacts. |
