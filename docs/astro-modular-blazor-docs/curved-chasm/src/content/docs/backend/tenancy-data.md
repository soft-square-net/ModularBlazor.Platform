---
title: Tenancy and tenant data
description: How the WebApi host resolves the tenant of every request, keeps the tenant directory, gives each tenant its own database on PostgreSQL, SQL Server, MySQL or Oracle, and migrates module schemas on activation.
sidebar:
  order: 10
---

This page describes what is **implemented** in `src/WebApi`. The design behind it is in
[Multitenancy across pools](/backend/multitenancy/) and the [auth design note](/backend/auth-design/).

The host resolves the tenant of every request, on every replica of every pool. The `tenancy` core module owns the
admin side: writing the tenant store and provisioning databases. Pools that don't load `tenancy` (sales, worker) still
know every tenant, because they read the tenant store themselves.

```text
request ─► host middleware (Tenancy/): X-Tenant header, then host name (X-Forwarded-Host), then the token's "tenant" claim
              │                         └─ tenant directory: TenantStore (schema "platform"), in memory per replica,
              │                            reloaded on startup, every 5 min and on the broker fanout "tenants.changed"
              ├─► ITenantContext (scoped, host) ─► any module service injects it (the module scope falls back to the host)
              └─► module endpoint ─► waits until the module is initialized for this tenant (migrations), then runs
```

## Where the pieces live

| Piece | Where | What |
| --- | --- | --- |
| `ITenantContext`, `TenantInfo`, `ITenantDirectory`, `ITenantInitializer`, `IModuleActivation`, `.TenantOptional()`, `.CrossTenant(...)`, `ICrossTenantGrants`, `CreateTenantScope(...)`, `TenancyNames` | `WebApi.Contracts/Tenancy` | Everything a module sees. Host-shipped, so one type identity and nothing that pins a module |
| `TenantDbContext`, `AddTenantDbContext<T>()`, `EfRepository<T>`, `DomainEventDispatcher`, `TenantStoreDbContext`, `TenantDatabases`, `DatabaseProviderAdapter`, `ProviderMigrationsAssembly` | `WebApi.Data` (host-shipped: EF Core 10 with four providers, Ardalis.Specification.EntityFrameworkCore) | The data layer modules share. Modules compile against it and never ship it |
| `ITenantOwned`, entity bases, `IRepository<T>` / `IReadRepository<T>`, `IDomainEvent` / `IDomainEventHandler<T>` | `WebApi.SharedKernel` (host-shipped, no EF) | See [Layered modules](/backend/runtime-modules/#layered-modules) and [domain events](/backend/create-a-module/#reactions-inside-the-module-domain-events) |
| Middleware, directory cache, `tenants.changed` bus, per-tenant module initialization | `WebApi/Tenancy` | `builder.AddPlatformTenancy("broker")`; `app.UseRouting(); app.UseTenancy();` |
| Directory admin, provisioning, seeding (acme, globex) | `tenancy` core module | Writes the tenant store, then `ITenantDirectory.NotifyChangedAsync` |

## Resolution rules

- The `X-Tenant` header wins. If the host name names a different tenant, the request gets **400**.
- With a token, the `tenant` claim must match the request's tenant (**403**), or is the tenant when the request names
  none.
- An unknown tenant gets **404** (header) or **403** (token claim), a suspended one **403**.
- **Foreign tenants (preview.8).** On a `.TenantOptional()` endpoint, a tenant this deployment does not know, from the
  token claim or the `X-Tenant` header, does not fail the request. It runs without a tenant, and
  `ITenantContext.ForeignTenantId` names the unknown tenant (`IsForeign` is true; `ResolvedBy` is `claim` when the token
  was issued for it, `header` when the request only named it). See [Foreign tenants](#foreign-tenants) below.
- Module endpoints need a tenant (**400** without one) unless they are `.TenantOptional()`. Host endpoints never need
  one. `greeting`, `identity` and `tenancy` are tenant-optional for now.
- Without a tenant store (a single local instance, no `ConnectionStrings:TenantStore`), the directory reads
  `Tenancy:Tenants` from configuration, and the tenancy write endpoints return 503.

## Foreign tenants

A central service (Organization in `Central` mode, for example) runs on one deployment, and users of other deployments
call it through their own gateway. Their tokens carry a `tenant` claim that only their deployment knows. Before
preview.8 the central host answered 403 ("The token's tenant ... does not exist") or 404 before any module code ran.

Now, **only on endpoints marked `.TenantOptional()`**:

| The request names | Result |
| --- | --- |
| a tenant this deployment knows, active | that tenant, as before |
| a tenant this deployment knows, suspended | **403**, as before |
| a tenant this deployment does not know (claim or header) | runs **without a tenant**, `ForeignTenantId` set |
| an unknown header and a token for another tenant | **403** (they must agree) |
| an unknown header on a host name that names a tenant | **400** |

Endpoints that need a tenant, and host endpoints, behave as before: 404 for an unknown header, 403 for an unknown
token tenant.

A foreign caller is never a plain no-tenant caller:

- `ITenantContext.ForeignTenantId` and `IsForeign` say where it came from. Code that branches on `Tenant is null` must
  check `IsForeign` too.
- `IAccessScopes` gives it **nothing**: no grants (not even grants stored under that tenant id) and no platform-role
  permissions, since its token was issued for another deployment. `.RequirePermission(...)` endpoints refuse it.
- Authorize it from the module's own data (Organization: its memberships and the connector clients it knows), using the
  token's `sub` and the foreign tenant id. Trust the id only when `ResolvedBy` is `claim`.

```csharp
group.MapGet("/units/{id}", async (Guid id, ITenantContext tenant, HttpContext http, IOrgAccess access, CancellationToken ct) =>
{
    if (tenant.IsForeign && tenant.ResolvedBy != "claim") return Results.Forbid();
    var allowed = tenant.IsForeign
        ? await access.ForeignMemberCanReadAsync(tenant.ForeignTenantId!, http.User.FindFirst("sub")?.Value, id, ct)
        : await access.CanReadAsync(id, ct);
    return allowed ? Results.Ok(/* ... */) : Results.Forbid();
}).TenantOptional();
```

## Cross-tenant calls

A token carries **one** tenant. A token for tenant A sent with `X-Tenant: B` is refused (**403**), as always. A module
that serves several publications of one deployment (the Archiving central service is the first) can open **one
endpoint** to callers from other tenants:

```csharp
group.MapPost("/deposits", Deposit).CrossTenant("archive.deposit");
```

The call is accepted only when **both** hold: the endpoint is marked `.CrossTenant(capability)`, and a **grant** allows
the caller's tenant to use that capability on the request's tenant. Grants come from `ICrossTenantGrants`. The host's
default reads `Tenancy:CrossTenant:Grants`, which is **empty**, so marking an endpoint opens nothing until a deployment
adds a grant:

```json
{ "Tenancy": { "CrossTenant": { "Grants": [
  { "Caller": "daily", "Server": "archive", "Capability": "archive.deposit" }
] } } }
```

`"*"` matches any tenant. A module that knows the agreements (Organization's tenant links) can register its own
`ICrossTenantGrants` instead.

| The token's tenant | Result |
| --- | --- |
| the request's tenant | as always |
| another **known, active** tenant, endpoint marked, grant exists | accepted: `Tenant` is the request's tenant, `CallerTenantId` is the caller's |
| another known tenant, endpoint **not** marked, or **no** grant | **403** |
| another known tenant that is suspended | **403** |
| a tenant the deployment does not know | as before (**403**, or foreign on a `.TenantOptional()` endpoint) |

The caller **holds nothing** in the serving tenant, like a foreign caller: `IAccessScopes` gives it no grants and no
platform-role permissions, and an impersonation token is refused. `ITenantContext.CallerTenantId` and `IsCrossTenant`
say who it is; authorize it from the module's own data (an agreement, a collection) with the token's `sub`. The token
already proves the caller's tenant, so the module may trust `CallerTenantId`.

### A background job as a tenant: tenant-bound service tokens

A service client's token has no tenant: each call names one with `X-Tenant`, and only the grants the client holds in that
tenant apply. So a background job of tenant B (a deposit rule) could not call tenant A's cross-tenant endpoint: A saw a
service client, not "tenant B". A client can instead ask the identity service for a token **bound to B**: add
`tenant=B` to its client-credentials request. The token then carries `tenant: "B"`, and the host treats it exactly like
a signed-in user of B (the table above).

It is allowed only when **the client's own list names B**: `Identity:ServiceClients:n:BoundTenants`, exact tenant ids
(no `"*"`; a client made in the admin UI has none; a client with no list is refused). It is only issued for the `api`
scope. Nothing else widens:

- The bound token is **narrower** than the plain one. The plain token works in every tenant where the client holds
  grants; the bound one works in B, and elsewhere only through a `.CrossTenant(...)` endpoint that a
  `Tenancy:CrossTenant:Grants` entry allows from B. The grants stay the gate.
- In the serving tenant it holds nothing (no grants, no roles); the module authorizes it from its own data.
- Removing a tenant from the list stops new tokens at once; tokens already issued expire with their lifetime.
- Every refusal is logged by the identity service (client, tenant, reason).

```json
{ "Identity": { "ServiceClients": [ { "ClientId": "archiving-service", "BoundTenants": [ "daily", "weekly" ] } ] } }
```

## Database per tenant, schema per module

- A tenant row names a **server** (a connection-string name, e.g. `tenant-data`) and a database; there are no secrets
  in the store.
- A module's `TenantDbContext` connects to the current tenant's database. The module's tables are kept apart in it
  (its own schema, or a table prefix on MySQL and Oracle), with their own migrations history table.
- `ITenantOwned` rows are stamped with the tenant, filtered by it (global query filter) and refused for another tenant
  on save: defence in depth now, and the shared-database option stays open.
- `SaveChangesAsync` first runs the handlers of domain events raised by tracked aggregates, so their changes are part
  of the same write ([Domain events](/backend/create-a-module/#reactions-inside-the-module-domain-events)).

### Migrations on activation

`AddTenantDbContext<T>()` registers an `ITenantInitializer` that migrates the module's schema:

- for every active tenant, when the module loads on a replica;
- for one tenant, when it is created or re-activated.

It runs behind the engine's own lock per (tenant database, context), so replicas migrate one at a time. A module
request waits up to 30 s for its tenant's initialization; a failure gives **503** and is retried on the next request.
Installing a module only stores the package: nothing runs until it is activated.

### Unload safety with EF Core

Each module gets its own EF internal service provider (`TenantEfServices`, one per engine, disposed with the module),
so EF's model and query caches, which are keyed by the module's types, never enter EF's process-wide cache. The
runtime calls `IModuleLifecycleObserver` (`Loaded` / `ReleasingAsync`); the initializer cancels and awaits its work
before the module's container is disposed. More in [Unloading runtime modules](/backend/runtime-module-unloading/).

A module that adds a singleton EF interceptor (`services.AddSingleton<IInterceptor>(...)`) used to fail with "AddInterceptors
... not building its own internal service provider", because singleton interceptors (materialization, query expression)
must live in the internal provider. `TenantEfServices` now has a constructor that takes the registered `IInterceptor`s
and puts them in every engine's provider (also as `ISingletonInterceptor` when they are one); DI picks it. The old
constructor stays. A singleton interceptor passed in the context options is still refused. Found with the Chat module on
real SQL Server, PostgreSQL, MySQL and Oracle servers.

### Encryption at rest per tenant

`ITenantDataKeys` and `TenantDataCipher` (Contracts, `Security/TenantDataKeys.cs`) let a module seal text per tenant,
opt-in. `CreateWrapped(purpose, tenantId, version)` makes a random 256-bit data key wrapped by `ISecretProtector`, and
`Unwrap(...)` opens it; purpose, tenant and version are the scope, so a wrapped key does not open for another. The
cipher seals text as `v{version}.{nonce}.{ciphertext}` (AES-256-GCM, with authenticated associated data). `Open` returns
text unchanged when it is not sealed, so a module can switch encryption on for existing rows. The default
implementation is registered next to `ISecretProtector`.

The platform keeps no key table: the **module** stores the wrapped key in its own tenant database. This protects a
stolen dump or backup, not the host operator, and losing the host's key ring loses every wrapped key. At the time of the
change no module used it yet (Chat was to follow). Tested in `WebApi.Tests`; the full suite was not run.

## Four database engines

Tenant databases, and the tenant store, can live on any of four engines, each with an EF Core 10 provider shipped by
the host:

| Engine | Provider | A tenant's database | A module's tables | Migration lock |
| --- | --- | --- | --- | --- |
| PostgreSQL | `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.3 | a database | schema `<module>` | `pg_advisory_lock` |
| SQL Server | `Microsoft.EntityFrameworkCore.SqlServer` 10.0.14 | a database | schema `<module>` | `sp_getapplock` |
| MySQL | `MySql.EntityFrameworkCore` 10.0.12 (Oracle's) | a database | prefix `<module>_` | `GET_LOCK` |
| Oracle | `Oracle.EntityFrameworkCore` 10.23.26400 | a schema-only user, signed in through the server account (proxy authentication) | prefix `<module>_` | `DBMS_LOCK` |

- **Servers are configuration:** `ConnectionStrings:<server>` plus `DatabaseServers:<server>:Provider` (`PostgreSql`
  when not set). The tenant store uses `DatabaseServers:TenantStore:Provider`.
- **Tenants of one deployment can sit on different engines.** `POST /api/tenancy/tenants
  {"id":"contoso","databaseServer":"tenant-sql"}` creates the database (on Oracle, the schema user), and every active
  module then migrates into it. An unknown server gets 400.
- **Engine differences live in one place:** `DatabaseProviderAdapter` handles connection strings, EF registration,
  creating the database, the lock and module isolation.
- **Why these packages:** Pomelo's MySQL provider stops at EF Core 9, so MySQL uses Oracle's
  `MySql.EntityFrameworkCore`. `System.Security.Cryptography.Pkcs` is pinned to 10.0.15 because the transitive 9.0.11
  has known vulnerabilities.

### Oracle: proxy authentication

The first design selected the tenant schema with `ALTER SESSION SET CURRENT_SCHEMA`. It broke in the lab: EF's Oracle
provider looks for its history table in `USER_TABLES`, which lists the *signed-in* user's tables, so the second replica
saw no history table, tried to create it again and failed with ORA-00955 on every retry.

Signing in as the tenant user, through the server account (`User Id=<TENANT>; Proxy User Id=<server account>`), makes
the session's own schema the tenant's. Provisioning creates the user, grants `CREATE SESSION`, `TABLE`, `SEQUENCE`,
`VIEW`, `PROCEDURE` and `TRIGGER`, and `GRANT CONNECT THROUGH <server account>`. It is idempotent:
`POST /api/tenancy/tenants/{id}/provision` re-runs it as a repair step.

### One migration set per engine

- Migrations ship inside the module assembly, one set per engine: `Migrations/<Provider>/`, namespace
  `….Migrations.<Provider>`. `ProviderMigrationsAssembly` replaces EF's `IMigrationsAssembly` and keeps only the set
  (and model snapshot) of the engine the tenant's database runs on.
- `src/WebApi/scripts/Add-Migration.ps1` runs `dotnet ef migrations add` once per engine and works around two
  dotnet-ef behaviours that break several sets in one project (the snapshot it updates, and where a first snapshot is
  written):

```powershell
./src/WebApi/scripts/Add-Migration.ps1 -Project ../ModularBlazor.Samples/samples/Inventory/src/WebApi.Modules.Inventory.Infrastructure -Name <Name>
```

- **Packages stay small:** module references to host-shipped projects carry `ExcludeAssets="runtime;native"`, so the
  providers' client libraries are never copied into a module package.

### Production notes

- Oracle: the server account needs `CREATE USER`, `ALTER USER`, `GRANT ANY PRIVILEGE` and `EXECUTE` on `DBMS_LOCK`
  (the lab uses SYSTEM). SQL Server provisioning needs `CREATE DATABASE`.
- Verified at runtime: tenant databases on all four engines, and the tenant store on PostgreSQL (the lab) and SQL Server
  (LocalDB, with subscriptions). The tenant store on MySQL and Oracle is only generated and model-checked.
- Provision with a privileged account and serve tenants with a least-privilege one (not modelled yet).

## Tenant subscriptions

A subscription is a period a tenant has paid for (or was granted): from `startsAt` (inclusive) to `endsAt` (exclusive),
with an optional plan and notes. Subscriptions live in the tenant store (table `platform.tenant_subscriptions`), next to
the tenants, so every replica could read them without a tenant database.

**They are informational only.** When a subscription ends, nothing happens by itself: the tenant keeps working. The
report lists the tenants an admin should look at, and the admin suspends a tenant by hand
(`POST /api/tenancy/tenants/{id}/suspend`). Tenant resolution never reads subscriptions.

| Rule | Answer when broken |
| --- | --- |
| The end is after the start | 400 |
| A tenant's subscriptions that are not cancelled never overlap (back-to-back is fine) | 409 |
| Extending only moves the end later, and not into the next subscription | 400 / 409 |
| A cancelled subscription stays in the history, no longer counts, and frees its period; it cannot be extended or cancelled again | 409 |

| Endpoint (all need `platform.tenants.manage`) | Does |
| --- | --- |
| `GET /api/tenancy/subscriptions?endingWithinDays=30` | The report: every tenant with its current and next subscription, `endsAt` (the end of the current subscription, followed through the ones that start exactly where it ends), `daysLeft`, `lastEndedAt` and `needsAttention` |
| `GET /api/tenancy/tenants/{id}/subscriptions` | The tenant's subscriptions, oldest first, cancelled ones included; each has a `state`: `Upcoming`, `Current`, `Ended` or `Cancelled` |
| `POST /api/tenancy/tenants/{id}/subscriptions` | New subscription: `{ startsAt, endsAt, plan?, notes? }` → 201 |
| `POST /api/tenancy/tenants/{id}/subscriptions/{subscriptionId}/extend` | `{ endsAt }`: a renewal of the same period |
| `POST /api/tenancy/tenants/{id}/subscriptions/{subscriptionId}/cancel` | `{ reason? }`: records who cancelled and when |
| `POST /api/tenancy/tenants/{id}/activate`, `/suspend` | The tenant's status, as actions (the same change as `PATCH` with `status`) |

`needsAttention` is true for an **Active** tenant that nothing covers now, or whose covered time ends within
`endingWithinDays`. Suspended tenants never need attention. The admin client module calls these through
`TenancyClient` ([typed clients](/backend/create-a-module/#typed-clients-for-the-module)).

## Adding tenant data to a module

The Inventory sample (`ModularBlazor.Samples`, `samples/Inventory`) is the example.

1. Name the entry project `*.Infrastructure` with the Module SDK (or set `ModuleUsesData=true` on a single project).
2. Derive from `TenantDbContext`: set `Schema`, configure in `ConfigureModel`.
3. Call `services.AddTenantDbContext<T>()`. That also registers `IRepository<T>` and `IReadRepository<T>`.
4. Add an `IDesignTimeDbContextFactory` that returns
   `new MyContext(TenantDbDesignTime.Options<MyContext>(args), TenantDbDesignTime.Tenant)`.
5. Add migrations, one set per engine, with `Add-Migration.ps1`.

## Work outside a request

Worker pools, consumers and jobs call `moduleServices.CreateTenantScope(tenantId)` for a module scope bound to that
tenant. Messages carry the tenant in the `tenant` header (`TenancyNames.MessageHeader`); platform jobs loop over
`ITenantDirectory.All`. Module hosted services are supported (they start without a tenant; see
[Hosted services](/backend/runtime-modules/#hosted-services)); module message consumers are not supported yet.

## Decisions

- **No Finbuckle.** The in-house layer is small, and Finbuckle's startup-registered stores, per-tenant options and
  shared-database focus fit a runtime that loads modules later poorly. Modules only see `ITenantContext`, so it could
  be swapped in later.
- **Elsa (the `elsa` module):** Elsa's tenant id is the platform tenant id. `ElsaPlatformTenantResolver` reads
  `ITenantContext` and `ElsaPlatformTenantsProvider` reads `ITenantDirectory` (built). Refreshing Elsa's tenants on
  `tenants.changed` is not built yet. Elsa keeps its own shared database (`elsa-db`, schema `elsa`) with `TenantId`
  columns, on PostgreSQL only, and must run on the host's EF Core version.

## Not covered yet

Per-tenant module enablement (plans), per-tenant module settings, dropping a module's schema on uninstall, and enforcing
subscriptions (by design they are informational; an admin suspends by hand).
