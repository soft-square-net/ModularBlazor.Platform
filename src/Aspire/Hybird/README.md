# Hybird: hybrid architecture lab (Aspire)

A runnable model of the research **combined target architecture**. One image (`src/WebApi/WebApi`) is deployed as several
**module pools**, each configured by `Modules__Pool`, `Modules__Role`, `Modules__Enabled__N` and `Modules__Excluded__N`. The pools sit behind a
**YARP gateway** and share **RabbitMQ**, **Redis** and **PostgreSQL** (tenant store plus per-tenant databases). Every
replica exports OpenTelemetry to the Aspire dashboard.

```bash
dotnet run --project src/Aspire/Hybird --launch-profile http
```

Tenant database servers on the other engines are opt-in, because their images are large and Oracle is slow to start.
Sizes on disk: SQL Server 2022 2.2 GB, MySQL 9.7 1.28 GB, Oracle Database Free 23.26.1.0 14.1 GB (a 3.7 GB download).
Oracle also publishes a smaller "lite" edition of Database Free; switching to it (`WithImageTag`) is untested here.

```bash
dotnet run --project src/Aspire/Hybird --launch-profile http -- --Lab:Engines=sqlserver,mysql,oracle
```

On the first run Aspire can give up on these large images while they are still downloading: the resource shows
"Failed to start" with "context deadline exceeded". Pull them once, then start the resources from the dashboard (or
restart the lab):

```bash
docker pull mcr.microsoft.com/mssql/server:2022-latest
```

```bash
docker pull docker.io/library/mysql:9.7
```

```bash
docker pull container-registry.oracle.com/database/free:23.26.1.0
```

**Stopping the lab:** use Ctrl+C in its terminal, which removes the containers. Killing the AppHost process leaves them
running; they then keep the data volumes in use, and the next run needs them stopped first.

| Resource | What it is |
|---|---|
| `gateway` (http://localhost:5080) | YARP. `/api/sales/**` and `/api/greeting/**` go to the sales pool; `/ai/ollama/**` goes to Ollama (see "Local AI"); everything else goes to core. `/pools/{core\|sales\|worker}/**` reaches one pool directly (lab only). Every answer carries `X-Robots-Tag: noindex, nofollow`, and `/robots.txt` (from the WebApi) disallows everything: only a tenant's site hosts may be indexed. |
| `identity` (http://localhost:5090) | Identity service (`src/WebApi/Identity/WebApi.Identity.Server`): OpenIddict + ASP.NET Core Identity, database `identity` on `tenant-data` (resource `identity-db`). Issuer `http://localhost:5090/`, audience `modular-webapi`, JWKS `/.well-known/jwks`. Clients `blazor-client` (Code + PKCE) and `elsa-workflows` (client credentials). Not routed through the gateway. See its README for flows, claims and dev accounts. |
| `core-1..2` | Core pool, Role=Api: every module except the extracted ones (sales pool, workflow pool), including the core modules identity, tenancy and client-modules (active by default) and any module you upload |
| `sales-1..4` | Sales pool, Role=Api, modules: sales, greeting (the sample module stands in for Sales) |
| `worker-1..2` | Worker pool, Role=Worker: modules load (services, consumers) but get no routes, and there is no public route |
| `broker` | RabbitMQ with the management UI |
| `redis` | Cache, locks, Data Protection keys, rate-limit counters |
| `tenant-data` | PostgreSQL: `TenantStore` (HybirdTenants: the tenant registry, schema `platform`), `tenant-acme`, `tenant-globex` (one database per tenant; each module gets its own schema in it), plus pgAdmin. Replicas get `ConnectionStrings:TenantStore` and the server itself as `ConnectionStrings:tenant-data`, which tenant rows name and new tenants' databases are created on. |
| `tenant-sql`, `tenant-mysql`, `tenant-oracle` (`Lab:Engines`) | Optional SQL Server, MySQL and Oracle Database Free (pluggable database `FREEPDB1`) servers for tenants. Replicas get `ConnectionStrings:<server>` and `DatabaseServers:<server>:Provider`. Create a tenant on one with `POST /api/tenancy/tenants {"id":"contoso","databaseServer":"tenant-sql"}`. |

**Elsa Studio (optional).** Serve the app the Elsa module repository builds (`studio/ElsaStudio.Host`) and start the
lab with `--Studio:Elsa:Address=<address as the gateway reaches it>`. The gateway is a container: for a server on this machine that is `http://host.docker.internal:<port>`, not `localhost`. The identity service then registers the clients `elsa-studio`
(scope `api`) and `elsa-viewer` (scope `elsa.view`, whose tokens the pools accept on `/api/elsa/elsa/api` and, besides,
only on `GET /api/content/run-records/{type}/{id}/runs/{runId}`), and
the gateway serves it under `/studio/elsa/` with `Content-Security-Policy: frame-ancestors 'self' <client origin>`
(published: set `Studio:Elsa:FrameAncestor` to the client's origin). Without the setting there is no route and no
client.

`GET /api/pool`, or `GET /pools/{pool}/api/pool`, shows which pool, role and replica answered, and which
connections it was wired to. It needs a token with `platform.modules.manage`.

## Logs (OpenSearch)

An optional logs stack, **on by default** (`Logs.cs`). Every .NET service (identity, all pool replicas) sends its
OpenTelemetry logs and traces to an **OpenTelemetry Collector**. The Collector stores them in **OpenSearch** and, in the
lab, also forwards everything to the Aspire dashboard, so the dashboard works as before.

```
identity, core-1 … workflow-2 ──OTLP──► otel-collector ──► opensearch ◄── opensearch-dashboards (http://localhost:5601)
                                              └──────────► Aspire dashboard (lab only)
```

| Resource | What it is |
|---|---|
| `opensearch` | OpenSearch 3.9, single node, volume `hybird-logs-data`. Daily indices `otel-logs-yyyy.MM.dd` and `otel-traces-yyyy.MM.dd`. |
| `opensearch-dashboards` | Search the logs: **Discover**, index pattern `otel-logs-*` (the default) or `otel-traces-*`. |
| `otel-collector` | OpenTelemetry Collector (contrib). Its configuration is in `Logs.cs`, passed in an environment variable. |
| `logs-setup` | Applies the retention policy (delete indices older than `Logs:RetentionDays`) and creates the index patterns, on every start. |

Settings, in `appsettings.json` or on the command line:

| Setting | Default | |
|---|---|---|
| `Logs:Enabled` | `true` | `false` removes the stack; the services send their telemetry straight to the Aspire dashboard again. |
| `Logs:RetentionDays` | `7` | Days to keep logs and traces. |
| `Logs:JavaOptions` | `-Xms1g -Xmx1g` | OpenSearch heap. |

```bash
dotnet run --project src/Aspire/Hybird --launch-profile http -- --Logs:Enabled=false
```

All four images are free and open source: OpenSearch and Dashboards (Apache 2.0), the Collector (Apache 2.0) and curl.
OpenSearch runs with its security plugin off, which is fine on a developer machine. Expect about 1.5 GB more memory.

Published, the stack replaces the Aspire dashboard (Compose and Kubernetes). Dashboards has no sign-in, so it is not
public: Compose binds it to `127.0.0.1:5601` on the host (use an SSH tunnel), and on Kubernetes use
`kubectl -n modularblazor port-forward svc/opensearch-dashboards-service 5601`. Turn on the OpenSearch security plugin
before exposing it any further. Publish with `Logs__Enabled=false` to leave the stack out and keep the Aspire dashboard.

## Mail (Mailpit, or Mailu)

**On by default** (`Mail.cs`, run mode): the identity service and every WebApi pool replica get `ConnectionStrings:mail`
and `Mail:*`. The identity service sends its invitations and password links, and the pools' `mail` core module sends
what modules ask for (see the identity service's README, "Email", and the WebApi README, "Mail"). A tenant's mail page
is **Mail** in the Blazor client. `Mail:Server` picks the server:

| `Mail:Server` | What runs | Read the mail at |
| --- | --- | --- |
| `mailpit` (default) | One **Mailpit** container (`mail`), SMTP on `localhost:5026`. Starts in seconds. | **http://localhost:5025** |
| `mailu` | A real mail server, **Mailu** 2024.06: `docker compose up` with [`mailu/docker-compose.yml`](mailu/docker-compose.yml), shown as one resource `mail` whose log is every container's. About 8 containers and 1 GB of images on the first start. | Webmail **http://localhost:5030/webmail**, admin **http://localhost:5030/admin**, as `admin@modular.internal` |

```bash
aspire run --apphost src/Aspire/Hybird/Hybird.csproj -- --Mail:Server=mailu
```

Either way nothing leaves the machine. With Mailu:

- The services send to Mailu's port 25 (`localhost:5031`) without a login: port 25 trusts the project's own networks,
  which a connection from this machine comes from (a network's gateway). The sender is `Mail:FromAddress`, which must
  not be in `modular.internal`: Mailu refuses its own accounts as an unauthenticated sender.
- `mailu/overrides/postfix` rewrites every recipient to the catch-all mailbox `admin@modular.internal`, so mail to any
  address (`someone@akhbar-news.localhost`) lands in one inbox; the To header keeps the real address.
- The lab domain is `modular.internal` (reserved for private use, so never a public domain; Mailu's sign-in refuses
  `.test` addresses). No antivirus, no webdav, no fetchmail; Roundcube webmail.
- `TLS_FLAVOR=mail`: TLS on the mail ports only, with a self-signed certificate the front makes on its first start;
  the web is plain HTTP. (`notls` would leave the webmail without IMAP: it connects through the front's TLS proxy.)
- Mailu needs a DNSSEC-validating resolver, so the project has its own networks (`192.168.203.0/24`, and
  `192.168.204.0/24` for the webmail) with Mailu's unbound resolver at `192.168.203.254`; one Mailu runs at a time on a
  machine (the lab's or the demo's). Only `127.0.0.1` ports are published: 5030 (web) and 5031 (SMTP).
- The parameters `mailu-admin-password` (`dev-mailu-admin`) and `mailu-secret-key` are lab values like the other
  dev secrets.
- Mailu keeps its data in the volumes of the Compose project `modularblazor-mailu`. Stopping the lab ends
  `docker compose up`; containers left running are reused by the next start. To remove everything:
  `docker compose -p modularblazor-mailu down -v`.

| Setting | Default | |
| --- | --- | --- |
| `Mail:Enabled` | `true` | `false` leaves mail out (the identity service then sends nothing and shows the links to pass on). |
| `Mail:Server` | `mailpit` | `mailpit` or `mailu`. |
| `Mail:FromAddress` | `no-reply@modular.local` | The sender of every email (tenants send under their own name). Not in `modular.internal` with Mailu. |
| `Mail:FromName` | `ModularBlazor` | |
| `Mail:ImageTag` | `v1.34` (Mailpit), `2024.06` (Mailu) | Image tag of the chosen server. |

**Published** (`aspire publish`), there is no mail container: the services get the deployment's own server from the
parameters `mail-server` (`smtp://host:587`, STARTTLS when the server offers it, or `smtps://host:465`; empty leaves mail
off), `mail-username`, `mail-password` and `mail-from-address`, plus `mail-webhook-secret` for a relay's delivery
reports (empty: none). For your own Mailu, install it with Mailu's setup
(https://setup.mailu.io, Compose or its Helm chart) on a host with ports 25/465/587/993 and the DNS records it lists (MX,
SPF, DKIM, DMARC, reverse DNS), create a sending account, and pass it here. A relay service (Amazon SES, Postmark, a
Microsoft 365 or Google Workspace SMTP relay) is set the same way through its SMTP endpoint. Postmark can also be used
through its API, which reports deliveries, bounces and complaints: `mail-server` `postmark://api.postmarkapp.com`,
`mail-password` its server token, and a Postmark webhook to `https://any:{mail-webhook-secret}@{gateway}/api/mail/webhooks/postmark`
(see the WebApi README, Mail). Mailpit and Mailu are MIT-licensed.
## Local AI (Ollama + Qwen3.5)

An optional local inference server, **off by default** (`Ai.cs`, not published; the first start downloads about 7 GB). **Ollama** serves one small
quantized model, **Qwen3.5 4B at Q4_K_M** (`qwen3.5:4b-q4_K_M`, about 3.4 GB), chosen to fit a laptop GPU with 4-8 GB
of VRAM while keeping good Arabic and English. The gateway routes it, so modules and tools call one address:

```
module / tool ──► gateway http://localhost:5080/ai/ollama/** ──(one request at a time)──► ollama ──► volume hybird-ollama-models
```

| Resource | What it is |
|---|---|
| `ollama` | `ollama/ollama:0.40.19`. Model weights in the volume `hybird-ollama-models` (`/root/.ollama`), so they download once. |
| `qwen` | The model. On the first start the dashboard shows it downloading; nothing waits for it, so the rest of the lab starts at once. Modules that need it later take `WithReference(ai.Model)` (`ConnectionStrings:qwen`). |

Laptop-safe settings on the container: `OLLAMA_MAX_LOADED_MODELS=1`, `OLLAMA_NUM_PARALLEL=1`, `OLLAMA_MAX_QUEUE=16`,
`OLLAMA_CONTEXT_LENGTH=8192`, `OLLAMA_FLASH_ATTENTION=1`, `OLLAMA_KV_CACHE_TYPE=q8_0` (halves the context's VRAM) and
`OLLAMA_KEEP_ALIVE=10m` (an idle model is unloaded and the GPU freed).

The gateway route `/ai/ollama/{**catch-all}` strips the prefix (`/ai/ollama/api/chat` → `/api/chat`, and the
OpenAI-compatible `/ai/ollama/v1/chat/completions`). Its cluster allows **one connection** to Ollama, so a second
request waits at the gateway until the first one has finished streaming; responses are **streamed** chunk by chunk
(no buffering); and the **activity timeout is 10 minutes** (it restarts on every chunk, so it bounds the wait in line plus
the time to the first token, not the length of the answer). For more machines later, each Ollama node becomes one more
destination of the cluster, each still limited to one request.

Settings, in `appsettings.json` or on the command line:

| Setting | Default | |
|---|---|---|
| `Ai:Enabled` | `false` | `true` adds Ollama to the lab. |
| `Ai:Model` | `qwen3.5:4b-q4_K_M` | Any Ollama tag: `qwen3.5:9b-q4_K_M` on 8 GB+ of VRAM, `qwen3.5:2b` for CPU only. |
| `Ai:Gpu` | none (CPU) | `nvidia` or `amd`. Needs the NVIDIA Container Toolkit (Linux) or Docker Desktop with WSL 2 and a current NVIDIA driver (Windows); without it the container does not start. |
| `Ai:ContextLength` | `8192` | Tokens per request; the main VRAM cost after the weights. |
| `Ai:KvCacheType` | `q8_0` | `f16` for full precision, `q4_0` to save more VRAM. |
| `Ai:KeepAlive` | `10m` | How long an idle model stays loaded. |
| `Ai:MaxQueue` | `16` | Requests Ollama queues before answering 503. |
| `Ai:RequestTimeoutMinutes` | `10` | The gateway's activity timeout for the route. |
| `Ai:ImageTag` | `0.40.19` | Ollama image tag (Qwen3.5 needs 0.17 or later). |

Run the lab with the GPU, then try it:

```bash
dotnet run --project src/Aspire/Hybird --launch-profile http -- --Ai:Enabled=true --Ai:Gpu=nvidia
```

```bash
curl http://localhost:5080/ai/ollama/api/chat -d '{"model":"qwen3.5:4b-q4_K_M","messages":[{"role":"user","content":"اكتب عنوانا لخبر عن الطقس"}]}'
```

The first start downloads the Ollama image (about 4 GB with the GPU libraries) and the model (about 3.4 GB); later
starts reuse both. `docker exec` into the `ollama` container and run `ollama ps` to see whether the model sits on the
GPU (`100% GPU`) or spilled onto the CPU. The route has no sign-in, which is fine on localhost; Phase 3 puts the AI
calls behind the platform's own authenticated endpoints. Ollama (MIT), the Qwen3.5 weights (Apache 2.0) and
`CommunityToolkit.Aspire.Hosting.Ollama` (MIT) are free to use.

## Deploying

The same model publishes to **Docker Compose** or to a **Helm chart**. `Deploy.cs` holds everything that differs from
the lab; run mode is unchanged.

```bash
aspire publish --apphost src/Aspire/Hybird/Hybird.csproj -o deploy/compose
```

```bash
Deploy__Target=kubernetes aspire publish --apphost src/Aspire/Hybird/Hybird.csproj -o deploy/helm
```

`aspire publish` writes files only and builds no images. `aspire deploy` also builds the images and, for Compose,
starts them.

### What publish mode changes

| | Run (lab) | Published |
|---|---|---|
| Environment | `Development`, dev certificates, dev accounts | `Production`, `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` |
| Public URLs | `http://localhost:5090`, `:5080`, `:5070` | `https://` + parameters `public-identity-host`, `public-gateway-host`, `public-client-host` |
| Identity | dev signing keys, seeded dev users | `signing.pfx` + `encryption.pfx` from `/certs` (password `identity-certificate-password`), one platform admin (`admin-email`, `admin-password`), redirect URIs and CORS for the client host only |
| Module catalog | `App_Data/modules-catalog` in the project folder | a volume every pool replica mounts at `/app/App_Data/modules-catalog` (Compose: named volume; Kubernetes: a `ReadWriteMany` PVC whose storage class is the `modules-storage-class` parameter) |
| Client | WebAssembly dev server | nginx image (`src/apps/blazor/ModularBlazor.BlzWebClient/Dockerfile`); `OIDC_AUTHORITY` and `WEBAPI_BASE_URL` are written into `appsettings.json` when it starts |
| Gateway | host port 5080, `/pools/*` routes | public endpoint, no `/pools/*` routes |
| Mail | Mailpit, or Mailu (`Mail:Server`) | the deployment's SMTP server or Postmark: `mail-server`, `mail-username`, `mail-password`, `mail-from-address`, `mail-webhook-secret` |
| Kubernetes only | | one ingress per public host (class `nginx`, TLS Secret `<name>-ingress-tls`) |

Parameters (passwords, host names) become entries in `.env` (Compose) or `values.yaml` (Helm). TLS ends in front of
the services: at the ingress, or at a reverse proxy in front of Compose.

### Compose

1. Fill `.env`: the parameters, each `*_IMAGE` (images you built and pushed, or let `aspire deploy` do it) and each
   `*_PORT` (`8080` for the .NET images).
2. Put `signing.pfx` and `encryption.pfx` in `certs/` next to `docker-compose.yaml`.
3. `docker compose up -d`. The gateway listens on 5080, identity on 5090, the client on 5070. Put a TLS proxy in front
   that maps the three public host names to them.

### Kubernetes (Helm)

```bash
kubectl create namespace modularblazor
```

```bash
kubectl -n modularblazor create secret generic identity-certificates --from-file=signing.pfx --from-file=encryption.pfx
```

```bash
helm upgrade --install modularblazor deploy/helm -n modularblazor -f prod-values.yaml
```

`prod-values.yaml` sets the `parameters.*` values: the images in your registry, the host names, the passwords and
`modules_catalog.modules_storage_class` (for example `azurefile`, `efs-sc` or an NFS class). The TLS Secrets come from
cert-manager or are created by hand. The pool replicas become StatefulSets because they mount the catalog volume.

### Terraform

Aspire has no Terraform output. Use Terraform for what the chart runs on (the cluster, the registry, DNS, and managed
PostgreSQL, Redis and RabbitMQ if you replace the containers), and install the chart with the `helm_release` resource,
passing the `parameters.*` values from Terraform outputs.

### Not covered yet

- Each pool replica is its own resource, so the output names ten images (`core-1`, `core-2`, ...) that are all the
  WebApi image: point them at one tag.
- PostgreSQL, Redis and RabbitMQ are still containers with volumes. For production, use managed services and pass
  their connection strings instead.
- Not deployed to a real cluster yet: the output was checked with `docker compose config` and `helm lint`.

## Verified

- **Gateway balancing (L7):** the gateway balances **per request** across replicas. With 12 requests each: core 6/6, sales 3/3/3/3, worker 6/6.
- **Wiring:** every replica receives `broker`, `redis` and `TenantStore` connection strings.
- **Pool rules:** each pool applies only the modules it enables. Activating `greeting` through a core replica made all 4 sales replicas load it and map routes, made both workers load it without routes, and left core unloaded.
- **Broadcast convergence:** install, activate, deactivate, settings, unload and uninstall made through **one** replica converged on all 8 replicas. Every replica binds its own queue to `modules.state` (8 bindings).
- **Zero-downtime swap:** a re-install (upgrade) plus a settings change under load gave **300 of 300 requests 200**. The new settings were live on every replica afterwards.
- **Tenancy (2026-11-11):**
  - **Resolution through the gateway:** `X-Tenant: acme` → acme (header); `Host: acme.localhost` → acme (host, via the gateway's `X-Forwarded-Host`). A client-sent `X-Forwarded-Host` is overwritten by the gateway. An unknown tenant gets 404, and a tenant-required module route without a tenant gets 400.
  - **Seeding:** the `tenancy` module seeded acme and globex into the tenant store on first start.
  - **Database per tenant:** the `inventory` sample, uploaded to the core pool, migrated its `inventory` schema into `tenant-acme` and `tenant-globex` on activation. `GET /api/inventory/` reports the tenant's own database. Rows written for acme and globex stayed separate on both core replicas.
  - **Provisioning:** `POST /api/tenancy/tenants {"id":"initech","hosts":["initech.localhost"]}` created `tenant-initech`. Both core replicas migrated inventory into it and served `Host: initech.localhost` from it. All 4 sales replicas, which don't load `tenancy`, knew initech through `tenants.changed`.
  - **Lifecycle unchanged:** `greeting` install, activate (200 on all sales replicas), deactivate (404 everywhere), unload and uninstall all converged over `modules.state`. Greeting was collected on every sales replica.
  - **Unload with EF Core:** in the first run one core replica kept inventory, rooted by an OpenTelemetry pooled log record holding an EF `DbUpdateException` (from a duplicate-SKU 409). After `FrameworkCaches.ClearIdleLogRecords`, the same scenario on a fresh lab collected inventory on both core replicas within about 10 s, in two cycles. As with the other modules, the unload's own GC passes aren't enough, so it shows under `/unloading` first.
  - **Layered module with specifications and repositories:** inventory 1.1.1 (Domain / Application / Infrastructure, Ardalis on EF Core 10), uploaded to the core pool, picked up its existing schema and data without re-migrating. Create 201, duplicate SKU 409 (domain rule), issuing more than in stock 409, list with a spec 200, for acme and initech. Two full cycles (activate, requests, deactivate, unload) were collected on both core replicas within a few seconds, after the `s_loadFields` fix in `FrameworkCaches.ClearExpressionCaches`. Without the fix, every copy that ran the SKU specification stayed loaded.
  - **Four database engines** (`Lab:Engines=sqlserver,mysql,oracle`, with the platform-admin token from `dotnet user-jwts`):
    - **Upload:** inventory 1.2.0, which ships a migration set per engine, was uploaded to the core pool. The PostgreSQL tenants (acme, globex, initech) kept their data and history.
    - **Provisioning:** tenants created on `tenant-sql` (contoso), `tenant-mysql` (umbrella) and `tenant-oracle` (hooli, piedpiper) got their database or schema and the engine's migration set.
    - **Requests:** on both core replicas, every engine served create 201, duplicate SKU 409, issue 200, over-issue 409 and list.
    - **Oracle bug found and fixed:** the first Oracle design (`CURRENT_SCHEMA`) failed on the second replica with ORA-00955. Proxy authentication fixed it; `hooli` was repaired with `POST /api/tenancy/tenants/hooli/provision`, and `piedpiper` worked on both replicas from the start.
    - **Unload:** inventory was then collected on both core replicas within seconds.
    - **Not covered:** the tenant store on a non-PostgreSQL engine.
  - **Suspend:** `PATCH /api/tenancy/tenants/initech {"status":"Suspended"}` gave 403 on both core and all 4 sales replicas, by header and by host name. `{"status":"Active"}` restored 200 everywhere.
  - **Restart:** tenants (including the provisioned initech) survived a lab restart (Postgres volume).

## Module state across replicas

Module state uses one shared catalog plus a broadcast:

```
admin call ─► any replica ─► catalog (modules.json + packages, cross-process lock): desired state per module
                    │
                    ├─► SyncAsync here
                    └─► RabbitMQ fanout "modules.state" ─► every other replica ─► SyncAsync
```

- **Desired state:**
  - `Active`: loaded, with routes in Api pools.
  - `Inactive`: loaded, no routes.
  - `Installed`: unloaded.
  - Removed: unloaded.
- **Only enabled modules:** a pool applies only the modules in `Modules__Enabled` (empty: every module), never those in
  `Modules__Excluded`. The core pool takes every module except the extracted ones, so an uploaded module (e.g. a module
  repo's `dynamicfields`) is served without editing `AppHost.cs`.
- **Core modules come by default:** every replica seeds the core modules its release ships (`identity`, `tenancy`) into the catalog as `Active` on startup, once under the catalog lock, then broadcasts `core-seeded`. Only the core pool enables them here. See `src/WebApi/WebApi/README.md`, "Core modules".
- **Swap instead of restart:** a newer `InstalledAt` (re-install) or changed settings makes a replica load a fresh copy. The fresh copy's routes replace the old ones in one update, and only then is the old copy released, so there is no 404 window.
- **The catalog is the source of truth:** the message only says "something changed", so a lost message is repaired by the next one, or by the sync on startup and on subscribe.
- **Released copies collect late:** old copies often appear under `/api/admin/modules/unloading` for a while after the swap. Heap dumps later showed only the active copy in each replica.

The production version is the same shape, with the catalog in the modules table instead of `modules.json`.

## Design notes found while building it

- **Replicas are separate resources, not `WithReplicas`.**
  - Behind Aspire's replica proxy (like a Kubernetes ClusterIP service), YARP sees one address. Its pooled keep-alive connection then pinned **100 %** of traffic to a single replica, which was measured.
  - Aspire doesn't allow replicas without that proxy.
  - Addressing each replica directly is what the production setup should do as well: YARP or the mesh gets pod endpoints (a headless service or service discovery), not a connection-balanced VIP. This is the same rule as for gRPC.
- **Admin calls reach one replica, so state must be broadcast.**
  - Before the broadcast, an install or activate through the gateway reached one replica, and `/api/greeting` returned 404 on 3 of 4 sales replicas.
  - Hence the shared catalog plus `ModuleStateChanged` above.

## Not modelled locally

- **Client:** the CDN for the Blazor WASM `_framework` files.
- **Edge:** TLS and the WAF.
- **Gateway:** JWT validation and rate limiting are described in the research but not configured yet. Tenant resolution runs in every replica (see `src/WebApi/WebApi/README.md`, "Multi-tenancy"); the gateway only forwards the host name.
- **Tenant hosts:** `acme.localhost` / `globex.localhost` resolve to 127.0.0.1 in most browsers; with curl send `-H "Host: acme.localhost"` to http://localhost:5080.
- **Scaling:** autoscaling (the sales HPA) and scaling the worker pool on queue lag (KEDA).
