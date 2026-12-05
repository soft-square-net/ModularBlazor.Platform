---
title: Runtime modules
description: How the platform's WebApi host installs, activates and serves a module uploaded while the API runs, on every replica of every pool, without a restart.
sidebar:
  order: 8
---

The platform's WebApi host (`src/WebApi/WebApi` in `ModularBlazor.Platform`) uploads, activates and serves a module
**while the API runs**, and every replica of every pool converges on the same module state. This page explains the
mechanism and its measured limits.

| Project | Role |
| --- | --- |
| `WebApi` | The host. `Modularity/` holds the runtime. The same image runs as every pool. |
| `WebApi.Contracts` | `IRuntimeModule`, `ModuleManifest` and `IModulePipeline`. The host references it, so it is always shared. |
| `Modules/Core/*` | Core modules (`identity`, `tenancy`, `client-modules`, `menus`), shipped with every WebApi release. |
| `ModularBlazor.Samples`: `samples/Greeting` | A sample custom module (one project). The host does **not** reference it: its build output is zipped and uploaded. |
| `ModularBlazor.Samples`: `samples/Inventory` | A sample custom module split into Domain, Application and Infrastructure projects. |
| `ModularBlazor.Samples`: `samples/Pulse` | A sample module with a private pipeline and a hosted service. |
| `ModularBlazor.Module.Shifts`, `ModularBlazor.Module.Content` | The newsroom modules (layered): rota and shift grants; Posts and their workflow. See [Contents](/modules/contents/). |
| `ModularBlazor.Module.Elsa` | Elsa 3.9 as a runtime module with a private pipeline and `HotUnload = false`. See [Elsa](/modules/elsa/). |
| `Aspire/Hybird` | A runnable lab: gateway, four pools, identity service, broker, Redis, PostgreSQL. See [Hybrid architecture lab](/backend/hybrid-lab/). |

Paths are under `src/WebApi/` of `ModularBlazor.Platform`, except `Aspire/Hybird` (`src/Aspire/Hybird`); the custom
modules live in their own repositories ([Repositories and packages](/backend/repositories/)). Step-by-step instructions for
building, packing and deploying your own module: [Create a module, A to Z](/backend/create-a-module/).

## Core and custom modules

Core modules live in `src/WebApi/Modules/Core/`, custom modules in their own repositories. Both work the same way at runtime (same load context, overlay
container, swap and broadcast); they differ in how they arrive:

| Kind | Built | Arrives in the catalog | Removable |
| --- | --- | --- | --- |
| Core (`Modules/Core/`) | By the WebApi build, with every release; output copied to `CoreModules/<AssemblyName>/` | Seeded as `Active` on startup | Can be deactivated, unloaded and reconfigured, but not uninstalled or replaced by an upload (`409`); upgraded only by a release |
| Custom (module repos) | On their own, with the Module SDK, outside the WebApi release | Uploaded by an admin (`POST /api/admin/modules`) | Fully: install, activate, deactivate, unload, uninstall |

- `Modules/Directory.Build.props` and `Core/Directory.Build.props` set up the core modules and their packaging.
- The Module SDK (`soft.square.net.ModularBlazor.Module.Sdk`) gives custom modules the same layer rules (`<Name>.Domain`,
  `<Name>.Application`, `<Name>.Infrastructure`) from NuGet. The Infrastructure project is the module's entry assembly.
- A pool applies either kind only if its `Modules:Enabled` list includes it, or the list is empty, and its
  `Modules:Excluded` list does not include it.

### The core modules

| Module | Project (`Modules/Core/`) | Routes |
| --- | --- | --- |
| `identity` 1.2.0 | `WebApi.Modules.Core.Identity` | `GET /api/identity/me` (with permissions), `POST /users/names`; grant admin `GET`/`POST /grants`, `DELETE /grants/{id}`; `GET /permissions` (the permission catalog). See [Authentication: implementation](/backend/auth-implementation/) |
| `tenancy` 2.3.0 | `WebApi.Modules.Core.Tenancy` | `GET /api/tenancy/tenants`, `/tenants/{id}`, `/current`; `POST /tenants` (provisions the database), `PATCH /tenants/{id}` (rename, hosts, suspend), `POST /tenants/{id}/activate`, `/suspend`, `/provision` (repair); reading the list or one tenant, and all writes, need `platform.tenants.manage`; subscriptions (`GET /subscriptions` report, `/tenants/{id}/subscriptions` add, extend, cancel; informational only). See [Tenancy and tenant data](/backend/tenancy-data/) |
| `client-modules` 1.0.0 | `WebApi.Modules.Core.ClientModules` | The Blazor client's module catalog: `GET /api/client-modules/manifest`, files, uploads, install, settings, versions. See [The Blazor client for WebApi](/guides/blazor-webapi-client/#client-module-management) |
| `menus` 1.0.0 | `WebApi.Modules.Core.Menus` | Administrators' changes to the menus, per platform and per tenant: `GET /api/menus` (anyone, with an ETag), `GET`/`PUT /api/menus/admin` (`menus.manage` in the tenant, or `platform.modules.manage`). See [Menus](/guides/menus/) |
| `mywork` 1.0.0 | `WebApi.Modules.Core.MyWork` | `GET /api/my-work`: the caller's work items across modules. See [My work](/backend/my-work/) |

**Seeding.** On startup, before the first sync, each replica registers every shipped core package under the catalog
lock, so concurrent replicas seed once:

- not in the catalog → installed as `Active`, marked `Core`, with the package hash;
- a different package hash and a shipped version ≥ the catalog's → upgraded in place, keeping the admin's state and
  settings;
- the catalog holds a newer version (an older replica during a rolling release) → left alone, never downgraded.

If anything changed, the replica publishes `core-seeded` so replicas that are already running re-sync. Seeding never
resets an admin's choice. `Modules:CorePath` (default `CoreModules`) points elsewhere if needed. During development a
rebuild changes the package hash, so a restarted replica re-seeds (swaps) the module even at the same version; bump the
version for real releases.

## Layered modules

Business modules (content, shifts, sales, the Inventory sample) use clean-architecture layers. Small glue
modules (`identity`, `tenancy`, `greeting`) stay single projects: three projects there add build and packaging
overhead without protecting any domain logic.

```text
ModularBlazor.Module.<Name>/src/
  WebApi.Modules.<Name>.Domain          aggregates, rules, DomainException      → WebApi.SharedKernel
  WebApi.Modules.<Name>.Application     use cases, specifications, DTOs         → Domain, WebApi.Contracts
  WebApi.Modules.<Name>.Infrastructure  IRuntimeModule, endpoints, DbContext,   → Application, WebApi.Data, Carter
                                        migrations (the entry assembly)
```

- **Build setup:** the Module SDK picks each layer's references by project-name suffix, so a layer
  project only references the layer below it. Every host-shipped assembly (SharedKernel, Contracts, Data, EF Core,
  Ardalis, Carter) is compiled against and never shipped: the package is the module's three assemblies only.
- **Endpoints live in the entry assembly:** the runtime maps only the `ICarterModule` types of the assembly that holds
  `IRuntimeModule`.
- **`WebApi.SharedKernel`** (host-shipped, no EF): `IAggregateRoot`, `EntityBase<TId>`, `AggregateRoot<TId>`,
  `ITenantOwned`, `DomainException`, and `IRepository<T>` / `IReadRepository<T>` (Ardalis.Specification, aggregate
  roots only).
- **Repositories:** `AddTenantDbContext<T>()` registers `EfRepository<T>` in the module's container over its first
  DbContext; a module with several contexts binds aggregates with `AddTenantRepository<TContext, T>()`. Repositories
  read and write the current tenant's database; `Add`, `Update` and `Delete` save immediately.
- **Specifications:** reads go through `Specification<T>` / `Specification<T, TResult>`; lists project to DTOs with
  `Select` and use `AsNoTracking`.
- **No MediatR:** application services instead. MediatR's reflection-built handler and pipeline caches are static
  and keyed by module types, so they would keep modules from unloading. A module may ship a **source-generated**
  mediator ([Mediator](https://github.com/martinothamar/Mediator)) privately: its handler table is code in the
  module's own assembly and it is registered in the module's container, so it unloads with the module
  ([conditions](/backend/create-a-module/#a-source-generated-mediator-inside-the-module)).
- Ardalis.Specification 9.3.1 targets EF Core 9 and runs on the host's EF Core 10; verified in the lab.

Tenant data, migrations and the four database engines: [Tenancy and tenant data](/backend/tenancy-data/).

## Lifecycle

```text
upload ─► Install ─► Activate ─────────► Deactivate ─► Unload ─► Uninstall
          │          │                    │             │
          │          ├ load assembly      ├ routes 404  ├ dispose module services
          │          ├ build services     │             ├ evict framework caches
          │          └ map routes (live)  │             └ unload the load context
          └ read the manifest in a throw-away load context, register it in the catalog
```

Each admin call writes a **desired state** to the shared catalog. Every replica then converges on it:

| Desired state | Set by | On every replica whose pool enables the module |
| --- | --- | --- |
| `Installed` | install (new module), unload | Not loaded |
| `Active` | activate | Loaded; routes mapped in `Api` pools |
| `Inactive` | deactivate | Routes removed; stays loaded if it was loaded |
| removed | uninstall | Unloaded, package deleted |

- **Install** stores the package, reads the manifest from the assembly, and registers it with its default settings.
  Re-installing an existing module is an **upgrade**: it keeps the module's state and swaps every replica to the new
  version.
- **Activate** loads the assembly, builds the module's services and maps its routes. They answer immediately.
- **Deactivate** removes the routes (404) but keeps the module loaded, so activating again is instant.
- **Unload** also disposes the module's services and unloads its assemblies; see
  [Unloading runtime modules](/backend/runtime-module-unloading/).
- **On startup** a replica converges on the catalog, so modules marked `Active` come back online.

The catalog is `modules.json` plus the packages, in one folder shared by every replica.

## A module

```csharp
public sealed class GreetingModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("greeting", "Greeting", "1.0.0", "greeting")
    {
        DefaultSettings = new Dictionary<string, string?> { ["Greeting:Prefix"] = "Hello" }
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
        services.Configure<GreetingOptions>(settings.GetSection("Greeting"));
        services.AddSingleton<GreetingCounter>();
        services.AddScoped<GreetingService>();
    }
}

public sealed class GreetingEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/{name}", (string name, GreetingService greetings) => greetings.Greet(name));
    }
}
```

Its endpoints are served under `/api/{RoutePrefix}` (here `/api/greeting/...`). While the module is routed, it has
its own OpenAPI document, `/openapi/modules/greeting.json`, listed in Scalar at `/scalar`; see
[OpenAPI and Scalar](#openapi-and-scalar).

## Pools and replicas

The same image runs as every pool. Three settings decide what an instance does:

| Setting | Values | Effect |
| --- | --- | --- |
| `Modules:Pool` | a name (`core`, `sales`, `worker`) | Shown in status and logs; the origin of broadcast messages |
| `Modules:Role` | `Api` (default) or `Worker` | `Api` maps the routes of active modules; `Worker` loads them (services, consumers) without routes |
| `Modules:Enabled` | list of module ids; empty means all | The pool applies only these modules and ignores the rest of the catalog |
| `Modules:Excluded` | list of module ids; empty by default | The pool never applies these modules, even when `Modules:Enabled` is empty: "every module except the extracted ones" |

An admin call reaches **one** replica, through the gateway. Without help, the other replicas would never hear about
it: before the broadcast existed, activating `greeting` this way left `/api/greeting` answering 404 on three of the
four sales replicas. So module state is a **shared catalog plus a broadcast**:

```text
admin call ─► any replica ─► catalog (modules.json + packages, cross-process lock): desired state per module
                    │
                    ├─► SyncAsync here
                    └─► RabbitMQ fanout "modules.state" ─► every other replica ─► SyncAsync
```

- **The catalog is the source of truth.** Writes happen under a cross-process lock. The `ModuleStateChanged`
  message only says "something changed", so a lost message is repaired by the next one, or by the sync that runs on
  startup and right after subscribing.
- **`SyncAsync` is idempotent.** It unloads modules that are no longer wanted here, swaps modules whose package or
  settings changed, then brings every enabled module to its desired state.
- **Every replica binds its own exclusive queue** to the `modules.state` fanout exchange, so each one receives every
  change. A replica ignores its own messages: it has already applied the change.
- **The broadcast is optional.** It is enabled when `ConnectionStrings:broker` is set
  (`builder.AddRuntimeModuleBroadcast("broker")`); a single instance without a broker works the same, minus the
  broadcast.

### Swap without downtime

A re-install (newer `InstalledAt`) or a settings change makes each replica **swap**: it loads a fresh copy, replaces
the old copy's routes with the new ones in one data-source update, and only then releases the old copy. Requests
never see a 404 window: in the lab, an upgrade plus a settings change under load returned 300 of 300 requests
with 200. If the fresh copy fails to load, the replica keeps the running copy and reports the error.

## Four problems and how they are solved

### 1. The route table is built at startup

`ModuleEndpointDataSource` is an `EndpointDataSource` added to the app once, empty. On activation, the module's
`ICarterModule.AddRoutes()` runs against a private `ModuleRouteBuilder`, inside a route group
`/api/{prefix}`. The resulting endpoints go into the data source, which signals its change token, and routing
rebuilds without a restart. Deactivation removes them the same way; a swap replaces them in a single update.

### 2. The DI container is frozen after startup

A module installed later cannot add services to the host's container. `ModuleContainer` is an **overlay
container** per module:

- Module services (`GreetingService`, `GreetingCounter`, `IOptions<GreetingOptions>`) are built in the overlay.
- Everything else (`ILogger`, host options, scoped request services) comes from the host.
- Each module endpoint runs with `HttpContext.RequestServices` set to a module scope layered over the request
  scope, so module scoped services live exactly one request.
- **A type that mentions a module type is always built in the overlay**, even `ILogger<GreetingService>`. The host
  container caches every type it is asked about, and that cache would keep the module in memory forever.

### 3. Type identity across load contexts

Each module loads into its own **collectible `AssemblyLoadContext`** (`ModuleLoadContext`):

- Any assembly the host already ships (framework, Carter, `WebApi.Contracts`) resolves from the host. Otherwise
  the module's `IRuntimeModule` would be a different type from the host's and every cast would fail.
- The module's private dependencies (the sample uses Humanizer) load into its own context, using its
  `.deps.json`.
- Assemblies load **from bytes**, so the package files are never locked and can be replaced while a replica still
  runs the old version.

### 4. OpenAPI must follow the routes

The data source is also registered as an `IActionDescriptorChangeProvider`, and the app's DI-level
`EndpointDataSource` is subscribed at startup. Without that subscription it keeps its first list of endpoints:
OpenAPI goes stale and the old endpoints stay in memory.

## OpenAPI and Scalar

OpenAPI is on in Development, or anywhere with `OpenApi:Enabled=true` (`OpenApi/ModularOpenApi.cs`). Every routed
module gets **its own document**, and Scalar lists the documents that exist right now.

| URL | Content |
| --- | --- |
| `/openapi/webapi.json` | The host's built-in endpoints: module admin, `/api/pool`, `/health` |
| `/openapi/modules/{id}.json` | One module's endpoints; **404** unless the module is routed on this replica |
| `/openapi` | The documents available right now: `[{name, title, url, isDefault}]` |
| `/scalar` (`/` redirects there) | Scalar; its document switcher lists the same documents and is rebuilt on every page load |

- **One slot, many modules.** Modules arrive after the DI container is built, so they cannot be registered as named
  OpenAPI documents. The host registers two: `webapi`, which filters out every endpoint carrying
  `RuntimeModuleMetadata` (so it never touches module types), and an internal `modules` slot.
  `/openapi/modules/{id}.json` sets the requested module in an `AsyncLocal`, and the slot's `ShouldInclude` keeps only
  that module's endpoints. The document is generated on demand through `IOpenApiDocumentProvider` and is not cached.
- **The list follows the routes.** It is read from the live module endpoints, so a module drops out of Scalar as soon
  as it is deactivated or unloaded.
- **Module services are not request bodies.** ApiExplorer asks the host container whether a parameter is a service, and
  the host does not know module services. `ModuleServiceParameterFilter` drops the inferred body of module endpoints
  whose request delegate declared none.
- **Behind the gateway**, documents are per replica, so they show what that pool routes. The gateway's
  `/pools/{pool}/**` routes send `X-Forwarded-Prefix: /pools/{pool}`; document URLs and each document's server URL are
  built from it (routing ignores it). So `/pools/sales/scalar` lists `greeting`, and "Try it" stays on
  `/pools/sales/...`. See the [Hybrid architecture lab](/backend/hybrid-lab/#openapi-and-scalar-per-pool).

`/openapi/v1.json` no longer exists.

## Hosted services

`IHostedService`s a module registers in `ConfigureServices` (`AddHostedService<T>()`, a `BackgroundService`) are run
by the runtime, because the generic host only knows services registered at startup:

- They start after the module copy is loaded, on `Api` and `Worker` pools alike. On a swap they start only after the
  old copy's services have stopped, so two copies never run the same consumer or scheduler at once.
- They stop in reverse order, awaited within `HostedServiceTimeout` (10 s), before the module's container is disposed:
  on unload, swap and host shutdown.
- A failing service (constructor, `StartAsync`, a faulted `ExecuteAsync`, a stop timeout) is logged and reported in
  the module listing (`hostedServices` with state and error). It never stops the host or the other services.
- They start on a clean execution context, without the activating request's tenant or `HttpContext`. Work for a
  tenant needs `moduleServices.CreateTenantScope(tenantId)` or, like Elsa's poller, an API call that names the tenant.

Every replica of every pool that enables the module runs its own copy. A job that must run once per cluster needs a
distributed lock or leader election; it is not provided by the runtime.

## Private pipelines

A module that hosts a library which wires itself with middleware (`app.UseXyz()`, `UseRouting`/`UseEndpoints`) instead
of Carter endpoints implements `IModulePipeline` next to `IRuntimeModule`:

```csharp
public sealed class ElsaModule : IRuntimeModule, IModulePipeline
{
    public void ConfigurePipeline(IApplicationBuilder app)
    {
        app.UseRouting();
        app.UseWorkflowsApi();
    }

    public void ConfigureEndpoint(IEndpointConventionBuilder endpoint) => endpoint.RequireAuthorization();
}
```

- The host maps one catch-all endpoint, `/api/{RoutePrefix}/{**path}`, that runs a pipeline built from the module's
  own container. Inside it `PathBase` ends with the prefix, so routes are relative.
- It runs after the host's middleware: the tenant is resolved and the caller authenticated. `ConfigureEndpoint` adds
  conventions to the catch-all, such as `.RequireAuthorization()` or `.TenantOptional()`.
- The module's Carter routes, if any, are more specific and win over the catch-all.
- The pipeline gets its own `RouteOptions` and matcher, so its endpoints never join the host's route table and are
  disposed with the module. Those are internal framework types reached by reflection: re-verify after a .NET upgrade.

## Modules that cannot unload: `HotUnload = false`

Some libraries keep process-wide state (static caches, global registrations) that pins their assemblies; Elsa is one.
Such a module sets `HotUnload = false` in its manifest:

| Operation | With `HotUnload = false` |
| --- | --- |
| Install, activate, deactivate | Work as usual |
| Unload, uninstall | **409**, unless the call adds `?deferred=true`: routes go now, the loaded copy is released at the next restart |
| Re-install (upgrade), settings change | The running copy is kept; the listing shows `restartRequired: true` and the `loadedVersion` still running. Apply it with a rolling restart of the pool |

Give such a module a pool of its own so its restarts don't disturb other modules.

## Settings

Manifest defaults are copied into the catalog at install time. The admin can replace them
(`PUT /api/admin/modules/{id}/settings`); every replica that has the module loaded **swaps** to a copy configured
with the new values, without downtime. A re-install keeps the admin's values for keys the new version still has.

Settings are stored in plain text in the catalog: never put secrets there. A module only sees its own settings, not
the host configuration. The one exception today is hard-coded: the runtime copies Elsa's connection string, client
credentials and URLs from the host configuration into the module with id `elsa` (see
[Elsa: secrets and settings](/modules/elsa/#secrets-and-settings)). A general, operator-allowlisted mechanism for host
secrets is still to be designed. Those keys are host-only: the settings API never stores them, and a pool that runs `elsa`
without them shows a setup error on the Host modules page.

**Host overrides.** `Modules:Settings:{id}:{key}` in an instance's configuration replaces setting `{key}` of module
`{id}` when that instance loads the module, over the catalog's value. Use it for values that differ per deployment,
such as `Modules__Settings__client-modules__ClientModules__Path=/data/client-modules`.

- Overrides are never written to the catalog.
- The log names their keys (not their values) at load.
- They are read at load time, so a change needs a restart.
- They are plain configuration, so they are no place for secrets either.

**Local modules (Development only).** `Modules:Local:{id}=<folder>` points the runtime at a module's build output.
On startup, the runtime installs the folder like an upload when its files changed, and activates it the first time.
Module playgrounds use it, so a rebuild and a restart show a change without packing or uploading. Outside
Development the setting is ignored.

## Not covered yet

- A real modules table instead of `modules.json` and a lock file.
- Package signing and verification. (The admin API is protected: it needs `platform.modules.manage`.)
- Module message consumers (hosted services are supported; the tenant-scope primitive exists).
- A general way to give a module host secrets (only `elsa` gets them, hard-coded).
- Keyed services inside modules.
- Restoring `.nupkg` dependencies: ship dependencies in the `.zip` form instead.
- Draining in-flight requests before an unload (a swap needs none: the old copy keeps serving until it is replaced).

Endpoints, settings and packaging rules: [runtime modules API reference](/reference/runtime-modules-api/).
