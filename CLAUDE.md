# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

ModularBlazor.Platform: a cloud-distributed modular monolith on .NET 10. One WebApi image runs as several module
pools behind a YARP gateway; server modules and Blazor WebAssembly client modules are installed, activated and
unloaded **at runtime**; tenants (SaaS subscriptions) each get their own database. Business modules (Content, Shifts,
Storage, Elsa, samples) live in **separate repositories** and build against this repo's NuGet packages.

The long-form docs are authoritative and detailed; read the relevant section before changing a subsystem:
- `README.md` — client modules, menus, layouts, packages/Module SDK, naming
- `src/WebApi/WebApi/README.md` — server module lifecycle, core modules, multi-tenancy, DB engines/migrations, auth, live updates
- `src/Aspire/Hybird/README.md` — the lab topology (gateway, pools, identity, infra), logs, deployment
- `src/WebApi/Identity/WebApi.Identity.Server` README — OIDC flows, claims, dev accounts

## Commands

Solution file is `ModularBlazor.slnx`. Target framework is set once in the root `Directory.Build.props` (`net10.0`).

```powershell
dotnet build ModularBlazor.slnx
dotnet test ModularBlazor.slnx
dotnet test tests/WebApi.Tests --filter "FullyQualifiedName~Tenancy"        # single class/namespace
dotnet test tests/WebApi.Tests --filter "FullyQualifiedName=<Ns>.<Class>.<Method>"   # single test
```

- Run the whole platform (gateway :5080, identity :5090, Blazor client :5070, PostgreSQL, Redis, RabbitMQ, OpenSearch) with Aspire — needs Docker:
  `dotnet run --project src/Aspire/Hybird --launch-profile http`
  Optional tenant DB engines: append `-- --Lab:Engines=sqlserver,mysql,oracle`. Stop with Ctrl+C (killing the AppHost leaves containers running).
- Run the WebApi host alone: `dotnet run --project src/WebApi/WebApi --launch-profile http` (requests in `src/WebApi/WebApi/WebApi.http`).
- Add an EF migration (one set per engine — always use the script, never plain `dotnet ef migrations add`):
  `./src/WebApi/scripts/Add-Migration.ps1 -Project <module Infrastructure project> -Name <Name>`
  Tenant store: `-Project src/WebApi/WebApi.Data -Context TenantStoreDbContext -MigrationsDir Migrations/TenantStore -Namespace soft.square.net.WebApi.Data.TenantStore.Migrations`.
- Pack the platform NuGet packages (contracts + Module SDK, one version from `build/Platform.Packaging.props`): `./build/pack-platform.ps1` (CI: `.github/workflows/platform-packages.yml`, publishes on `v*` tags).
- Clean all bin/obj: `./scripts/clean_solution.ps1`.
- `src/MudTail` is a Node/Vite project (`MudTail.esproj`); building the solution runs `npm run build` there (and `npm install` if `node_modules` is missing), so Node.js must be installed.

Tests use xUnit v3 + Shouldly (bUnit for client components). `WebApi.Tests` (some) and `WebApi.IntegrationTests` use
Testcontainers (RabbitMQ, PostgreSQL), so Docker must be running for them. `*Fixture*` projects under `tests/` are
fixture modules built as test inputs, not test projects.

## Architecture

### Topology (Aspire lab, `src/Aspire/Hybird/AppHost.cs`)
Client ─► **YARP gateway** ─► **module pools**. Every pool runs the same `src/WebApi/WebApi` image, configured by
`Modules__Pool`, `Modules__Role` (`Api` | `Worker`), `Modules__Enabled__N`, `Modules__Excluded__N`: `core` (everything not
extracted), `sales`, `worker` (modules load, no routes). Pools share RabbitMQ (`broker`: state/tenant/grant fanouts),
Redis (cache, locks, Data Protection keys, rate limits) and PostgreSQL (tenant store + per-tenant DBs). The identity
service (OpenIddict + ASP.NET Core Identity) is **not** behind the gateway. `Deploy.cs` covers publish targets (Compose, Helm, Terraform).

### Server runtime modules (`src/WebApi/WebApi/Modularity/`)
Minimal API + Carter host that installs/activates/unloads modules (`.dll`, `.zip`, `.nupkg`) without restart.
Lifecycle: Install ─► Activate ─► Deactivate ─► Unload ─► Uninstall. Key mechanisms:
- `ModuleLoadContext`: collectible ALC per module; host-shipped assemblies always come from the default context (type identity).
- `ModuleContainer`: overlay DI container per module over the host container; module endpoints run in a module scope.
- `ModuleEndpointDataSource`: hot route table; only `ICarterModule` types in the assembly holding `IRuntimeModule` are mapped, under `/api/{prefix}`.
- `ModuleRuntime` seeds **core modules** (`src/WebApi/Modules/Core/*`: identity, tenancy, client-modules, menus, branding, mywork) from `CoreModules/` on startup. They are ordinary runtime modules (deactivatable, upgraded only by a release; DELETE → 409).
- Development: `Modules:Local:{id}` points at a module's build output folder for rebuild+restart without uploading.

**Unload safety is a core constraint.** Avoid anything that caches module types in static/process-wide state: no MediatR
(use application services or a source-generated mediator registered inside the module), each module gets its own EF
internal service provider (`TenantEfServices`), and hosted services must stop cleanly. Keep host trimming off.

### Contracts and shared layers (host-shipped; modules compile against, never ship)
- `WebApi.Contracts` — `IRuntimeModule`, `ModuleManifest`, tenancy (`ITenantContext`, `ITenantDirectory`…), security (`RequirePermission`, `IAccessScopes`, `PlatformPermissions`…).
- `WebApi.SharedKernel` — entity bases, `ITenantOwned`, `IRepository<T>`/`IReadRepository<T>` (Ardalis.Specification), no EF.
- `WebApi.Data` — `TenantDbContext`, `AddTenantDbContext<T>()`, `EfRepository<T>`, tenant store, `DatabaseProviderAdapter` (PostgreSQL, SQL Server, MySQL, Oracle). Modules import `SharedData.props`.
- `src/WebApi/Modules/Directory.Build.props` (and the Module SDK in `src/ModularBlazor.Module.Sdk`) pick references **by project-name suffix**: `*.Domain` → SharedKernel; `*.Application` → Domain + Contracts; `*.Infrastructure` (entry assembly: `IRuntimeModule`, endpoints, DbContext, migrations) → Application + Data + Carter. Host assemblies are referenced with `ExcludeAssets="runtime;native"` so packages contain only the module's own assemblies. Small glue modules stay single-project.

### Multi-tenancy (`src/WebApi/WebApi/Tenancy/`, `tenancy` core module)
Tenant resolved per request: `X-Tenant` header, then host name (`X-Forwarded-Host`), then the token's `tenant` claim
(claim must match). Tenant directory is cached per replica, refreshed on the `tenants.changed` broker fanout. Database per
tenant; each module gets its own schema (or table prefix on MySQL/Oracle) and migrations history table. Migrations ship
in the module assembly as `Migrations/<Provider>/` and apply on activation (per active tenant) and on tenant creation.
Module endpoints require a tenant unless marked `.TenantOptional()`. Out-of-request work uses `CreateTenantScope(tenantId)`;
messages carry the tenant in the `tenant` header.

### Auth
JWT bearer from the identity service (`Auth:Authority`, audience `modular-webapi`); inbound claim mapping off. Secure by
default (fallback policy requires auth). Permissions are looked up server-side from grants (tenant × user × permission ×
scope, optional time window), never carried in tokens; `platform-admin` holds all platform permissions. Module activation
fails if a module uses undeclared permissions (`ModuleManifest.Permissions`) or its own requirement types/named policies.

### Blazor WebAssembly client (`src/apps/blazor/ModularBlazor.BlzWebClient`)
Ships no features: everything, including layouts and the MudTail theme, is a **client module** loaded at runtime.
`ModuleManager` loads the manifest from `GET api/client-modules/manifest` (startup modules first, then the user's manifest
after sign-in, ETag-cached), lazy-loads a module on navigation by route prefix (`EnsureLoadedAsync`), and
`ActiveModuleService` applies/removes module styles and scripts per page. Signs in with OIDC Code + PKCE and calls the
WebApi via the gateway.
- Client modules are Razor class libraries described by assembly attributes from `src/ModularBlazor.Abstractions`: `[ClientModule(...)]`, `[MenuGroup]`/`[MenuLink]` (zones `main`/`secondary`/`user`, optional badges), `[LayoutKey]`, `[UseLayout]`. Never reference the client project from a module; inject the Abstractions contracts.
- In-repo client modules (`modules/client/*`: Layouts.Default/Admin/Public, UI.MudTail, Module.Admin, Module.Tenants) are built by `WebApi.csproj` into `CoreClientModules/` and seeded into the catalog. `modules/client/Directory.Build.props/.targets` reference Abstractions as `PrivateAssets` and embed `wwwroot` files into the assembly.
- Client-side role checks are UX only; enforce authorization on the server.

### Other
- `src/WebApi/WebApi.Client` + `src/WebApi/Modules/Core.Clients/*` — NSwag-generated typed API clients for core modules (`nswag.json`; OpenAPI documents in `src/WebApi/openapi`, exported with `src/WebApi/scripts/Export-ModuleOpenApi.ps1`).
- `src/Share.All` — shared client-side types (MudTail components, `HttpClientNames`).
- `src/MudTail` — Tailwind/vanilla-JS/GSAP UI framework backing the Blazor layouts.

## Conventions

- Every assembly and root namespace is prefixed `soft.square.net.` (`SoftSquarePrefix` in `Directory.Build.props`, which sets `AssemblyName`/`RootNamespace`). Module **ids** stay short (`Module.Admin`, `tenancy`); only files carry the prefix.
- `Nullable` and `ImplicitUsings` are enabled everywhere; keep framework packages on `10.0.*` aligned with the host.
- Don't pass `-p:Version` to builds — it's global and re-versions `WebApi.Contracts` too; use module-specific version properties.
- A core module rebuild changes its package hash, so restarted replicas re-seed it even at the same version; bump versions for real releases.
