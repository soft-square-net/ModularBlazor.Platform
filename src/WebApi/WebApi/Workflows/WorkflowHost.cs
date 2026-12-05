using System.Security.Cryptography;
using System.Text.Json;
using Carter;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modularity;

namespace soft.square.net.WebApi.Workflows;

/// <summary>
/// Which service clients are the workflow engine, from the host's configuration only:
/// <list type="bullet">
/// <item><c>Workflows:Domains:{domain}:ClientId</c>: the one client that sends a domain's commands;</item>
/// <item><c>Workflows:CatalogClients:N</c>: the clients that may read the provider catalog.</item>
/// </list>
/// Nothing is set by default, so a host that sets neither refuses every command and every catalog read.
/// </summary>
internal sealed class ConfiguredWorkflowIdentities(IConfiguration configuration) : IWorkflowIdentities
{
    /// <summary>The engine's first client, the newsroom's: no other domain may use it.</summary>
    internal const string NewsroomClient = "elsa-workflows";

    internal const string Domains = "Workflows:Domains";

    public string? ClientIdOf(string domain)
    {
        if (string.IsNullOrWhiteSpace(domain) || domain.Contains(':')) return null;
        if (Of(domain) is not { } client) return null;
        if (!domain.Equals(WorkflowDomain.Newsroom, StringComparison.OrdinalIgnoreCase)
            && (Same(client, NewsroomClient) || Same(client, configuration["Identity:ElsaClient:ClientId"])))
            return null;
        // One client for two domains would let either domain's runs act in the other.
        var shared = configuration.GetSection(Domains).GetChildren()
            .Any(other => !Same(other.Key, domain) && Same(other["ClientId"]?.Trim(), client));
        return shared ? null : client;
    }

    private string? Of(string domain) =>
        configuration[$"{Domains}:{domain}:ClientId"]?.Trim() is { Length: > 0 } client ? client : null;

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the caller is one of the catalog's clients: a service token's subject is its client id. Never someone
    /// acting as another.
    /// </summary>
    internal static bool MayReadCatalog(IConfiguration configuration, System.Security.Claims.ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && ActingClaims.ActorOf(user) is null
        && user.FindFirst(PlatformClaims.Subject)?.Value is { Length: > 0 } subject
        && configuration.GetSection("Workflows:CatalogClients").GetChildren()
            .Any(c => string.Equals(c.Value?.Trim(), subject, StringComparison.Ordinal));
}

/// <summary>
/// <c>GET /api/workflow-providers</c>: the workflow declarations of the modules that are active in the module catalog,
/// so an engine in another pool can learn them without reading any module's files. For the workflow service identity
/// only (<c>Workflows:CatalogClients</c>); it changes nothing. The catalog is the same for every tenant.
/// </summary>
public sealed class WorkflowCatalogEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app) =>
        app.MapGet(WorkflowProviderCatalog.Route,
                async (HttpContext context, IConfiguration configuration, WorkflowProviderReader reader, CancellationToken ct) =>
                {
                    if (!ConfiguredWorkflowIdentities.MayReadCatalog(configuration, context.User))
                        return Results.Problem("Only the workflow service identity reads this catalog.",
                            statusCode: StatusCodes.Status403Forbidden);
                    try
                    {
                        var catalog = await reader.ReadAsync(ct);
                        var tag = $"\"{catalog.Revision}\"";
                        context.Response.Headers.ETag = tag;
                        context.Response.Headers.CacheControl = "no-cache";
                        return context.Request.Headers.IfNoneMatch.Contains(tag)
                            ? Results.StatusCode(StatusCodes.Status304NotModified)
                            : Results.Ok(catalog);
                    }
                    // Never a part of the catalog: a missing provider would look removed. The engine keeps its last copy.
                    catch (ModuleException e) { return Results.Problem(e.Message, statusCode: e.StatusCode); }
                })
            .RequireAuthorization()
            .Produces<WorkflowProviderCatalog>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithTags("Workflows")
            .WithName("Workflows_ListProviders")
            .WithSummary("Workflow declarations of the active modules, for the workflow service identity.");
}

/// <summary>Builds the provider catalog from the module catalog.</summary>
internal sealed class WorkflowProviderReader(ModuleRuntime runtime)
{
    public async Task<WorkflowProviderCatalog> ReadAsync(CancellationToken ct)
    {
        var providers = await runtime.WorkflowProvidersAsync(ct);
        var revision = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(providers, JsonSerializerOptions.Web)));
        return new(revision, providers);
    }
}

public static class WorkflowHostExtensions
{
    /// <summary>
    /// What workflow providers need from the host: each domain's identity for modules
    /// (<see cref="IWorkflowIdentities"/>) and the provider catalog. After <c>AddRuntimeModules</c>.
    /// </summary>
    public static IServiceCollection AddPlatformWorkflowProviders(this IServiceCollection services)
    {
        services.AddSingleton<IWorkflowIdentities, ConfiguredWorkflowIdentities>();
        services.AddSingleton<WorkflowProviderReader>();
        return services;
    }
}
