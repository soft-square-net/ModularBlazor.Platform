using Carter;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using soft.square.net.WebApi.BadRequests;
using soft.square.net.WebApi.Indexing;
using soft.square.net.WebApi.Live;
using soft.square.net.WebApi.Localization;
using soft.square.net.WebApi.Lookups;
using soft.square.net.WebApi.Providers;
using soft.square.net.WebApi.Messaging;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.OpenApi;
using soft.square.net.WebApi.Packs;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;
using soft.square.net.WebApi.Workflows;

var builder = WebApplication.CreateBuilder(args);

// OpenAPI: /openapi/webapi.json (host endpoints) + /openapi/modules/{id}.json (one per routed module), Scalar at /scalar.
builder.Services.AddModularOpenApi();
builder.Services.AddCarter();
builder.Services.AddHealthChecks();
// Languages: each request runs in the caller's culture (Accept-Language; Arabic by default), texts from the embedded
// i18n/{culture}.json of each assembly, runtime modules included.
builder.Services.AddPlatformLocalization(builder.Configuration);
// Requests the endpoints cannot read (a required value missing, a wrong type, a body that is not JSON): a ProblemDetails
// in the request's language that names the parameter, never a stack trace (BadRequestProblems).
builder.Services.AddPlatformBadRequests();
// Tenancy on every replica: tenant directory (TenantStore, refreshed over the broker), ITenantContext per request,
// tenant databases and per-tenant module initialization. Before the runtime modules, so tenants load first.
builder.AddPlatformTenancy("broker");
// Runtime modules: install (upload + manifest) -> activate (load + services + routes) -> deactivate / unload / uninstall.
builder.Services.AddRuntimeModules(builder.Configuration);
// Workflow providers: modules' declarations for the workflow engine, and each domain's service identity (from the
// host's Workflows:* settings only; unset means nobody).
builder.Services.AddPlatformWorkflowProviders();
// Several replicas: broadcast lifecycle changes over the broker so every replica converges (needs ConnectionStrings:broker).
builder.AddRuntimeModuleBroadcast("broker");
// Integration events between modules: each module's outbox -> topic exchange "integration" -> a durable queue per
// subscriber module and pool (retries, dead letters). Without the broker, an in-process bus on this instance.
builder.AddPlatformIntegrationEvents("broker");
// Lookups: key/text lists over modules' entities, served under each module's prefix; the catalog at /api/lookups and
// ILookupClient for server-side checks by other modules (in process, or over Lookups:RemoteBaseUrl).
builder.Services.AddPlatformLookups();
// Contracts modules provide to each other: publish checks, keyword suggesters, trend sources (IPublishChecks, ...: in
// process, or over Providers:RemoteBaseUrl), CDN purgers (ICdnCache; no CDN by default) and Indexing:Indexable.
builder.Services.AddPlatformProviders(builder.Configuration);
// Configuration packs (/api/admin/packs and tenant seeds): each module's part is planned, installed and exported by the
// module itself (IConfigurationPackContributor), through the provider calls above.
builder.Services.AddConfigurationPacks();
// Outgoing mail (WebApi.Mail): the SMTP server and sender of section Mail or ConnectionStrings:mail, used by the "mail"
// core module's workers (IMailTransport). Without a server, mail is off and the module skips what it is asked to send.
soft.square.net.WebApi.Mail.MailServiceCollectionExtensions.AddPlatformMail(builder.Services, builder.Configuration);
// ITransactionalMail for modules: one message to one address now (a reader's confirmation), nothing queued or logged.
builder.Services.AddScoped<soft.square.net.WebApi.Contracts.Mail.ITransactionalMail, soft.square.net.WebApi.Mail.TransactionalMailSender>();
// Authentication (JWT from the identity service; dev tokens via dotnet user-jwts), a fallback policy that requires a
// signed-in caller, and permissions evaluated against per-tenant grants (IAccessScopes / IGrantStore for modules).
builder.AddPlatformSecurity("broker");
// A persisted Data Protection key ring (DataProtection:* settings) and ISecretProtector / ISecretVault for modules' secrets.
builder.AddPlatformDataProtection();
// Live: the SignalR hub /hubs/live (topics user:, unit: and {module}:{kind}:{key}, authorized from grants and the
// manifests' LiveTopics) and ILiveNotifier for modules; every replica gets every message over the broker fanout "live".
builder.AddPlatformLive("broker");
// Browser apps on another origin (the Blazor WebAssembly client calls the gateway from its own port): only the origins
// in Cors:AllowedOrigins (none by default). The bearer token travels in a header, so no credentials (cookies) are allowed.
var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
    policy.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod()));

// Telemetry to the Aspire dashboard (or any OTLP collector) when an endpoint is configured.
if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    builder.Logging.AddOpenTelemetry(logging =>
    {
        logging.IncludeFormattedMessage = true;
        logging.IncludeScopes = true;
    });
    builder.Services.AddOpenTelemetry()
        .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation())
        .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddRuntimeInstrumentation())
        .UseOtlpExporter();
}

var app = builder.Build();

app.UsePlatformLocalization(); // first: everything after it (errors included) runs in the request's culture
app.UsePlatformBadRequests();  // BadHttpRequestException -> 400 ProblemDetails, in that culture

// After routing (endpoint metadata): CORS (preflight requests are answered here, before authentication), then
// authenticate, resolve the tenant (header, host, token claim), then authorize (grants are per tenant).
app.UseClientModuleContent(); // /_content/{packageId}/** → the client-modules module, before routing picks the endpoint
app.UseRouting();
app.UseCors();
app.UsePlatformSecurity();

if (ModularOpenApi.IsEnabled(app.Configuration, app.Environment))
{
    app.MapModularOpenApi();
}

app.MapHealthChecks("/health").AllowAnonymous();
app.MapNonSiteRobots();   // /robots.txt "Disallow: /" for the platform's own hosts (site hosts are routed to Site)
app.MapCarter();          // endpoints compiled into this app, including the module admin API and /api/pool
app.MapRuntimeModules();  // endpoints of modules activated at runtime
app.MapPlatformLive();    // the live hub (/hubs/live, WebSockets; the token in access_token)

app.Run();
