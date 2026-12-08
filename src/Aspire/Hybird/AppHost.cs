// Hybrid architecture lab: the research target architecture as a runnable Aspire model.
//
//   Client ─► YARP gateway ─► module pools (one WebApi image; EnabledModules + Role per pool; replicas)
//                                  │
//                                  ├─► broker (RabbitMQ)       integration events: outbox → topics → DLQ
//                                  ├─► Redis                   cache, locks, data-protection keys, rate-limit counters
//                                  └─► tenant data (Postgres)  tenant store + per-tenant databases
//
//   Mail (Mail.cs):            identity, pools ─SMTP─► Mailpit (inbox UI on :5025), or Mailu with Mail:Server=mailu (:5030)
//   Local AI (Ai.cs):          gateway /ai/ollama/** ─► Ollama (one small Qwen model, one request at a time)
//   Observability: every replica exports OpenTelemetry (traces, metrics, logs) to the Aspire dashboard.
//   Published (aspire publish), the same model becomes Docker Compose files or a Helm chart: see Deploy.cs.
//   Not modelled locally: the CDN (static Blazor _framework files) and edge TLS; see README.md.

using Aspire.Hosting.Yarp;
using Aspire.Hosting.Yarp.Transforms;
using Yarp.ReverseProxy.Transforms;

var builder = DistributedApplication.CreateBuilder(args);
// Set with Aspire user-secrets in development and a deployment secret store in production. A fresh clone has no user
// secret yet: the lab then uses the development value from the identity service's appsettings.Development.json.
var elsaClientSecret = builder.ExecutionContext.IsPublishMode
    || !string.IsNullOrEmpty(builder.Configuration["Parameters:elsa-client-secret"])
    ? builder.AddParameter("elsa-client-secret", secret: true)
    : builder.AddParameter("elsa-client-secret", "dev-elsa-workflows-secret", secret: true);
// The workflow engine's client for the provider catalog: it gets no grant and belongs to no domain. Its secret follows
// the same rule; the identity service and the workflow pool get it.
const string CatalogClient = "workflow-catalog";
var catalogClientSecret = builder.ExecutionContext.IsPublishMode
    || !string.IsNullOrEmpty(builder.Configuration["Parameters:workflow-catalog-client-secret"])
    ? builder.AddParameter("workflow-catalog-client-secret", secret: true)
    : builder.AddParameter("workflow-catalog-client-secret", "dev-workflow-catalog-secret", secret: true);

// The WebApi host's members client: member search with email addresses, for callers holding users.email.read. Same
// rule; the identity service and every pool get it (without it, pickers show names only).
var membersClientSecret = builder.ExecutionContext.IsPublishMode
    || !string.IsNullOrEmpty(builder.Configuration["Parameters:members-client-secret"])
    ? builder.AddParameter("members-client-secret", secret: true)
    : builder.AddParameter("members-client-secret", "dev-webapi-members-secret", secret: true);

// ---------------------------------------------------------------- shared infrastructure

// Message broker. Replicas receive ConnectionStrings:broker; the management UI is linked from the dashboard.
var broker = builder.AddRabbitMQ("broker")
    .WithManagementPlugin()
    .WithDataVolume("hybird-broker-data");

// Redis: shared state every replica needs (HybridCache, distributed locks, Data Protection keys, rate limits).
var redis = builder.AddRedis("redis")
    .WithDataVolume("hybird-redis-data");

// Tenant data: one server holding the tenant store and a database per tenant (database-per-tenant model).
// Replicas get ConnectionStrings:TenantStore (the registry of tenants, schema "platform") and ConnectionStrings:tenant-data
// (the server: a tenant row names this server plus its database, and new tenants' databases are created on it).
var tenantData = builder.AddPostgres("tenant-data")
    .WithDataVolume("hybird-tenant-data")
    .WithPgAdmin();
var tenantStore = tenantData.AddDatabase("TenantStore", databaseName: "HybirdTenants");
var elsaDatabase = tenantData.AddDatabase("elsa-db", databaseName: "ElsaWorkflows");
tenantData.AddDatabase("tenant-acme");
tenantData.AddDatabase("tenant-globex");

// Optional tenant database servers on the other engines, switched on by Lab:Engines (comma-separated: sqlserver,
// mysql, oracle; e.g. dotnet run --project src/Aspire/Hybird --launch-profile http -- --Lab:Engines=sqlserver,mysql,oracle).
// Each is one more server a tenant can be created on, e.g. POST /api/tenancy/tenants {"id":"contoso","databaseServer":"tenant-sql"}.
// Replicas get ConnectionStrings:<server> and DatabaseServers:<server>:Provider; modules migrate their schema there
// from the engine's migration set in their own assembly.
var engines = (builder.Configuration["Lab:Engines"] ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(e => e.ToLowerInvariant()).ToHashSet();
var databaseServers = new List<Action<IResourceBuilder<ProjectResource>>>
{
    replica => replica.WithReference(tenantData).WithEnvironment("DatabaseServers__tenant-data__Provider", "PostgreSql")
};
if (engines.Contains("sqlserver"))
{
    var sql = builder.AddSqlServer("tenant-sql").WithDataVolume("hybird-tenant-sql");
    databaseServers.Add(replica => replica.WithReference(sql).WaitFor(sql).WithEnvironment("DatabaseServers__tenant-sql__Provider", "SqlServer"));
}
if (engines.Contains("mysql"))
{
    var mysql = builder.AddMySql("tenant-mysql").WithDataVolume("hybird-tenant-mysql");
    databaseServers.Add(replica => replica.WithReference(mysql).WaitFor(mysql).WithEnvironment("DatabaseServers__tenant-mysql__Provider", "MySql"));
}
if (engines.Contains("oracle"))
{
    // Oracle Database Free: tenants are schemas in the FREEPDB1 pluggable database, created by SYSTEM.
    var oracle = builder.AddOracle("oracle").WithDataVolume("hybird-tenant-oracle").AddDatabase("tenant-oracle", "FREEPDB1");
    databaseServers.Add(replica => replica.WithReference(oracle).WaitFor(oracle).WithEnvironment("DatabaseServers__tenant-oracle__Provider", "Oracle"));
}

// ---------------------------------------------------------------- identity service (OpenIddict, its own database)

// Issues tenant-bound JWT access tokens (audience "modular-webapi") for every pool. A fixed port keeps the issuer
// stable: resource servers validate tokens with Authority = the issuer (deploy.IdentityIssuer) and read the keys from its JWKS.
// Not routed through the gateway: the issuer is one URL, and in production it gets its own host name.
const int IdentityPort = 5090;
// ModularBlazor.BlzWebClient's port: its redirect URIs and CORS origin are registered for it (see the client below).
const int BlzWebClientPort = 5070;
const int GatewayPort = 5080;
// Run mode: the localhost values above. Publish mode: public host names from parameters, Production, and the
// Compose or Kubernetes specifics (shared module catalog volume, identity certificates, ingresses).
var deploy = new Deployment(builder, IdentityPort, GatewayPort, BlzWebClientPort);
// Optional logs stack (Logs.cs): OpenTelemetry Collector -> OpenSearch + Dashboards. On by default; Logs:Enabled=false
// turns it off. The services added below send their telemetry to it through deploy.ConfigureService.
deploy.Logs = LogsStack.AddIfEnabled(builder, deploy);
// Optional local AI (Ai.cs): Ollama with one small quantized Qwen model, routed by the gateway at /ai/ollama/. Off by
// default (it downloads about 7 GB on first start); Ai:Enabled=true turns it on. Not published.
var ai = AiStack.AddIfEnabled(builder, deploy);
// Outgoing mail (Mail.cs): a Mailpit inbox that catches every message (invitations, password links), or with
// Mail:Server=mailu a Mailu server and its webmail. On by default; Mail:Enabled=false turns it off. Published: the
// deployment's own SMTP server from the mail-* parameters.
var mail = MailStack.AddIfEnabled(builder, deploy);
// Resource "identity-db" (names are unique across resources), database "identity", passed as ConnectionStrings:identity.
var identityDb = tenantData.AddDatabase("identity-db", databaseName: "identity");
var identity = builder.AddProject<Projects.WebApi_Identity_Server>("identity", launchProfileName: null)
    .WithHttpEndpoint(port: IdentityPort)
    .WithExternalHttpEndpoints()
    .WithEnvironment("Identity__ElsaClient__ClientSecret", elsaClientSecret)
    .WithEnvironment("Identity__MembersClient__ClientSecret", membersClientSecret)
    .WithEnvironment("Identity__ServiceClients__0__ClientId", CatalogClient)
    .WithEnvironment("Identity__ServiceClients__0__ClientSecret", catalogClientSecret)
    .WithEnvironment("Identity__ServiceClients__0__DisplayName", "Workflow provider catalog")
    .WithReference(identityDb, connectionName: "identity").WaitFor(identityDb)
    .WithHttpHealthCheck("/health");
deploy.ConfigureIdentity(identity);
mail?.Configure(identity);

// ---------------------------------------------------------------- Elsa Studio (optional)

// Elsa Studio is a static Blazor app the Elsa module repository builds (studio/ElsaStudio.Host). It is hosted only when
// Studio:Elsa:Address says where the gateway reaches it (the gateway is a container, so for a server on this machine:
// --Studio:Elsa:Address=http://host.docker.internal:5095): the identity service
// then registers its two clients (elsa-studio, and elsa-viewer for looking at a run) for the gateway's /studio/elsa/
// address, and the gateway serves it there, framed by the Blazor client only.
var studioAddress = builder.Configuration["Studio:Elsa:Address"];
if (!string.IsNullOrWhiteSpace(studioAddress))
{
    foreach (var client in (string[])["ElsaStudioClient", "ElsaViewerClient"])
        identity
            .WithEnvironment($"Identity__{client}__RedirectUris__0",
                ReferenceExpression.Create($"{deploy.GatewayUrl}/studio/elsa/authentication/login-callback"))
            .WithEnvironment($"Identity__{client}__PostLogoutRedirectUris__0",
                ReferenceExpression.Create($"{deploy.GatewayUrl}/studio/elsa/authentication/logout-callback"));
}

// ---------------------------------------------------------------- module pools (same image, different config)

// Extracted modules: each runs in its own Api pool, and the gateway routes its prefix there (see the YARP routes below).
// Sales pool: the module that needed independent scaling. The sample "greeting" module stands in for Sales here.
string[] salesModules = ["sales", "greeting", "shifts", "content"];
string[] workflowModules = ["elsa"];

// Core pool: every module except the extracted ones, so a module uploaded on the Host Modules page (e.g. a module
// repo's dynamicfields) is served through the gateway's catch-all route without editing this file. "identity",
// "tenancy" and "client-modules" are core modules: they ship with every WebApi release (CoreModules folder) and are
// seeded into the catalog as Active on first start. "client-modules" serves the Blazor client's module manifest and
// files (/api/client-modules, via the catch-all route).
var core = AddPool("core", role: "Api", replicas: 2, enabled: [], excluded: [.. salesModules, .. workflowModules]);
var sales = AddPool("sales", role: "Api", replicas: 4, enabled: salesModules);

// Worker pool: loads modules for their consumers and jobs, gets no public HTTP routes. In production it scales on
// queue lag (e.g. KEDA on the RabbitMQ queue length); locally it is a fixed count.
var worker = AddPool("worker", role: "Worker", replicas: 2, enabled: ["sales", "greeting"]);
var workflow = AddPool("workflow", role: "Api", replicas: 2, enabled: workflowModules);
foreach (var replica in workflow)
    replica.WithReference(elsaDatabase, connectionName: "elsa").WaitFor(elsaDatabase)
        .WithEnvironment("Identity__ElsaClient__ClientId", "elsa-workflows")
        .WithEnvironment("Identity__ElsaClient__ClientSecret", elsaClientSecret)
        // Host-only, handed to module elsa alone. A business domain adds Workflows__Domains__{domain}__ClientSecret
        // here, beside the ClientId every pool gets (the lab has no such domain yet).
        .WithEnvironment("Workflows__CatalogReader__ClientId", CatalogClient)
        .WithEnvironment("Workflows__CatalogReader__ClientSecret", catalogClientSecret)
        .WithEnvironment("Elsa__Schema", "elsa")
        .WithEnvironment("Elsa__IdentityAuthority", deploy.IdentityIssuer)
        .WithEnvironment("Elsa__PlatformApiBaseUrl", deploy.GatewayUrl);

// ---------------------------------------------------------------- edge: YARP gateway

var gateway = builder.AddYarp("gateway")
    .WithHostPort(GatewayPort)
    .WithConfiguration(yarp =>
    {
        // One cluster per pool with every replica as a destination: YARP balances per request (L7).
        // Pointing YARP at a single load-balanced address instead (Aspire's replica proxy, a Kubernetes ClusterIP
        // service) balances per TCP connection, and YARP's pooled keep-alive connection pins all traffic to one replica.
        var coreCluster = Cluster(yarp, "core", core);
        var salesCluster = Cluster(yarp, "sales", sales);
        var workerCluster = Cluster(yarp, "worker", worker);
        var workflowCluster = Cluster(yarp, "workflow", workflow);

        // Extracted modules go to their own pool; everything else to the core pool.
        NotIndexed(yarp.AddRoute("/api/sales/{**catch-all}", salesCluster));
        NotIndexed(yarp.AddRoute("/api/greeting/{**catch-all}", salesCluster));
        NotIndexed(yarp.AddRoute("/api/shifts/{**catch-all}", salesCluster));
        NotIndexed(yarp.AddRoute("/api/content/{**catch-all}", salesCluster));
        NotIndexed(yarp.AddRoute("/api/elsa/{**catch-all}", workflowCluster));
        if (!string.IsNullOrWhiteSpace(studioAddress))
        {
            // Same origin as /api/elsa/, so Studio calls the API directly. Only the gateway itself (the sign-in's hidden
            // frame) and the Blazor client may frame it. Published, the client's origin is not known here as text:
            // Studio:Elsa:FrameAncestor names it, and without it no other site may frame Studio.
            var framedBy = builder.Configuration["Studio:Elsa:FrameAncestor"]
                ?? (deploy.Publishing ? "" : $"http://localhost:{BlzWebClientPort}");
            NotIndexed(yarp.AddRoute("/studio/elsa/{**catch-all}", yarp.AddCluster("elsa-studio", [studioAddress])))
                .WithTransformPathRemovePrefix("/studio/elsa")
                .WithTransformResponseHeader("Content-Security-Policy", $"frame-ancestors 'self' {framedBy}".TrimEnd(),
                    append: false);
        }
        // The live hub (WebSockets; YARP upgrades and proxies them as they come). Any core replica serves any client:
        // the client skips negotiation, so one connection is one request and needs no sticky session, and every
        // replica receives every live message over the broker fanout "live", from whichever pool published it.
        NotIndexed(yarp.AddRoute("/hubs/live", coreCluster));
        // Local AI: one generation at a time, long timeout, streamed (see Ai.cs).
        if (ai is not null) NotIndexed(ai.Route(yarp));
        // Also /robots.txt: the WebApi answers "Disallow: /" (WebApi/Indexing/NonSiteRobots.cs).
        NotIndexed(yarp.AddRoute("/{**catch-all}", coreCluster));

        // Lab only: reach one pool directly (its admin API, /api/pool, /openapi, /scalar) through the gateway.
        // X-Forwarded-Prefix tells the pool which path it was reached through, so its Scalar and OpenAPI URLs keep it.
        // Not published: production reaches the pools only through the module routes above.
        if (!deploy.Publishing)
        {
            PoolRoute("core", coreCluster);
            PoolRoute("sales", salesCluster);
            PoolRoute("worker", workerCluster);
            PoolRoute("workflow", workflowCluster);
        }

        void PoolRoute(string pool, YarpCluster cluster) =>
            NotIndexed(yarp.AddRoute($"/pools/{pool}/{{**catch-all}}", cluster))
                .WithTransformPathRemovePrefix($"/pools/{pool}")
                // The default X-Forwarded transforms would overwrite the prefix with the (empty) PathBase.
                .WithTransformXForwarded(xPrefix: ForwardedTransformActions.Off)
                .WithTransformRequestHeader("X-Forwarded-Prefix", $"/pools/{pool}", append: false);

        // Only a tenant's site hosts may be indexed (Module.Seo, "Environments and leaks"). Every route above serves the
        // platform itself (API, Studio, live hub, local AI), so every answer on it, errors included, says noindex.
        // Site routes (host-matched, see Module.Site's README) must not use this: Site decides per page and per
        // environment (Indexing:Indexable), and answers their /robots.txt itself.
        static YarpRoute NotIndexed(YarpRoute route) =>
            route.WithTransformResponseHeader("X-Robots-Tag", "noindex, nofollow", append: false, ResponseCondition.Always);
    });
// The clusters name each replica by service-discovery name (http://core-1, ...); referencing the replicas gives
// the gateway the matching discovery entries.
foreach (var replica in core.Concat(sales).Concat(worker).Concat(workflow))
    gateway.WithReference(replica).WaitFor(replica);
ai?.Reference(gateway);
deploy.ConfigureGateway(gateway);

// soft.square.net.ModularBlazor.BlzWebClient: the Blazor WebAssembly client of the WebApi platform, served by the
// WebAssembly dev server on a fixed port. The port is part of its identity: the identity service registers
// http://localhost:5070/authentication/login-callback (and logout-callback) as redirect URIs of "blazor-client" and allows
// the origin for CORS; the pools allow it too (Cors__AllowedOrigins in AddPool). The browser signs in at the identity
// service (5090) and calls the gateway (5080) with the access token; wwwroot/appsettings.json holds both addresses,
// because a WebAssembly app reads no server-side environment.
// Published, it is an nginx image instead (Deploy.AddClient).
if (deploy.Publishing)
    deploy.AddClient(BlzWebClientPort);
else
    builder.AddProject<Projects.ModularBlazor_BlzWebClient>("blzwebclient", launchProfileName: null)
        .WithHttpEndpoint(port: BlzWebClientPort)
        .WithExternalHttpEndpoints()
        .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
        .WaitFor(identity)
        .WaitFor(gateway);

builder.Build().Run();

// A pool is N replicas of the same WebApi project; the pool, its role and the modules it may activate are
// configuration only. Each replica is its own resource so the gateway can address it directly (Aspire's
// WithReplicas only offers a shared proxied address). enabled: the modules the pool may activate (empty: every module);
// excluded: the modules it never activates, even when enabled is empty.
IResourceBuilder<ProjectResource>[] AddPool(string name, string role, int replicas, string[] enabled, string[]? excluded = null) =>
    Enumerable.Range(1, replicas).Select(n =>
    {
        var replica = builder.AddProject<Projects.WebApi>($"{name}-{n}", launchProfileName: null)
            .WithHttpEndpoint()
            .WithEnvironment("Modules__Pool", name)
            .WithEnvironment("Modules__Role", role)
            // One module catalog for every pool (stand-in for the modules table): each pool applies the modules it
            // enables. Lifecycle changes are broadcast over the broker ("modules.state") so every replica converges.
            .WithEnvironment("Modules__Path", "App_Data/modules-catalog")
            .WithReference(broker).WaitFor(broker)
            .WithReference(redis).WaitFor(redis)
            .WithReference(tenantStore).WaitFor(tenantStore)
            .WithEnvironment("DatabaseServers__TenantStore__Provider", "PostgreSql")
            // Tokens from the identity service: JwtBearer reads its discovery document and JWKS (http in the lab).
            .WithEnvironment("Auth__Authority", deploy.IdentityIssuer)
            .WithEnvironment("Auth__Audience", "modular-webapi")
            // The members client (user pickers: email addresses for callers holding users.email.read).
            .WithEnvironment("Auth__Members__ClientSecret", membersClientSecret)
            // Where a pool asks another module whether the caller may see a run's record (IRunRecordAccess).
            .WithEnvironment("Runs__RecordCheckBaseUrl", deploy.GatewayUrl)
            // Who may read the workflow provider catalog, which any pool may answer. A business domain's command
            // client goes here too, on every pool: Workflows__Domains__{domain}__ClientId.
            .WithEnvironment("Workflows__CatalogClients__0", CatalogClient)
            // The Blazor WebAssembly client calls the gateway from its own origin; YARP passes the preflight through.
            .WithEnvironment("Cors__AllowedOrigins__0", deploy.ClientOrigin)
            .WaitFor(identity)
            .WithHttpHealthCheck("/health");

        deploy.ConfigurePoolReplica(replica); // environment; publish mode: the shared module catalog volume
        foreach (var server in databaseServers) server(replica); // tenant-data plus the Lab:Engines servers
        mail?.Configure(replica); // the "mail" core module's workers send through the same server
        for (var i = 0; i < enabled.Length; i++)
            replica.WithEnvironment($"Modules__Enabled__{i}", enabled[i]);
        for (var i = 0; i < (excluded?.Length ?? 0); i++)
            replica.WithEnvironment($"Modules__Excluded__{i}", excluded![i]);
        return replica;
    }).ToArray();

static YarpCluster Cluster(IYarpConfigurationBuilder yarp, string name, IResourceBuilder<ProjectResource>[] replicas) =>
    yarp.AddCluster(name, replicas.Select(r => (object)r.GetEndpoint("http")).ToArray())
        .WithLoadBalancingPolicy("RoundRobin");
