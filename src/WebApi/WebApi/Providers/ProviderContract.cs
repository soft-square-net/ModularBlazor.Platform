using System.Text.Json;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Trends;
using soft.square.net.WebApi.Packs;

namespace soft.square.net.WebApi.Providers;

/// <summary>
/// What the host knows of one provider contract: the interface a module registers, how to ask it, how to check a request
/// and how to clean an answer (from a module in process or another pool alike). Only contract types, never a module's.
/// </summary>
internal abstract class ProviderContract
{
    /// <summary>JSON both ways over HTTP (web defaults: camelCase; enums carry their own names).</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public abstract string Name { get; }

    /// <summary>Serves one call of <c>POST /api/{prefix}/providers/{contract}/{key}</c> in the module's request scope.</summary>
    public abstract Task<IResult> ServeAsync(HttpContext http, string key, CancellationToken ct);

    public static readonly ProviderContract<IPublishCheck, PublishCheckRequest, PublishCheckResult> PublishCheck = new(
        ProviderContracts.PublishCheck, p => p.Key, r => r.IsValid(),
        (p, r, ct) => p.CheckAsync(r, ct),
        (result, _) => result.Findings is null ? null : new PublishCheckResult([.. result.Findings.Where(f => f is not null)]));

    public static readonly ProviderContract<IKeywordSuggester, KeywordSuggestionRequest, IReadOnlyList<KeywordSuggestion>> KeywordSuggester = new(
        ProviderContracts.KeywordSuggester, p => p.Key, r => r.IsValid(),
        // A source that runs only on request answers "nothing" on save; it is never run.
        (p, r, ct) => p.OnRequestOnly && !r.OnRequest ? Task.FromResult<IReadOnlyList<KeywordSuggestion>>([]) : p.SuggestAsync(r, ct),
        (result, request) => [.. result.Where(s => s is not null && s.IsValid()).Take(request.Take)]);

    public static readonly ProviderContract<ITrendSource, TrendRequest, IReadOnlyList<Trend>> TrendSource = new(
        ProviderContracts.TrendSource, p => p.Key, r => r.IsValid(),
        (p, r, ct) => p.TrendsAsync(r, ct),
        (result, request) => [.. result.Where(t => t is not null && t.IsValid()).Take(request.Take)]);

    /// <summary>
    /// A module's side of configuration packs: one envelope for its five operations. A call from outside is never the
    /// platform's own (<see cref="PackOperation.FromOutside"/>), so a caller cannot skip the rights check.
    /// </summary>
    public static readonly ProviderContract<IConfigurationPackContributor, PackOperation, PackResponse> ConfigurationPack = new(
        ProviderContracts.ConfigurationPack, p => p.Key, r => r.IsValid(), PackOperation.RunAsync,
        (result, request) => result.Answers(request) ? result : null, request => request.FromOutside());

    /// <summary>Whether the caller has rights a module keeps in its own data: asked when the host builds menus.</summary>
    public static readonly ProviderContract<IModuleAccessCheck, ModuleAccessRequest, ModuleAccessResult> ModuleAccess = new(
        ProviderContracts.ModuleAccess, p => p.Key, _ => true,
        (p, r, ct) => p.CheckAsync(r, ct),
        (result, _) => result);

    public static IReadOnlyDictionary<string, ProviderContract> All { get; } =
        new ProviderContract[] { PublishCheck, KeywordSuggester, TrendSource, ConfigurationPack, ModuleAccess }
            .ToDictionary(c => c.Name, StringComparer.Ordinal);
}

/// <param name="clean">The answer as the caller gets it; null when it is malformed.</param>
internal sealed class ProviderContract<TProvider, TRequest, TResult>(
    string name,
    Func<TProvider, string> key,
    Func<TRequest, bool> isValid,
    Func<TProvider, TRequest, CancellationToken, Task<TResult>> ask,
    Func<TResult, TRequest, TResult?> clean,
    Func<TRequest, TRequest>? fromOutside = null) : ProviderContract
    where TProvider : class where TRequest : class where TResult : class
{
    public override string Name => name;

    public bool IsValid(TRequest? request) => request is not null && isValid(request);

    public TResult? Clean(TResult? result, TRequest request) => result is null ? null : clean(result, request);

    /// <summary>The provider with <paramref name="providerKey"/> registered in <paramref name="services"/>, or null.</summary>
    public TProvider? Find(IServiceProvider services, string providerKey) =>
        services.GetServices<TProvider>().FirstOrDefault(p => p is not null && string.Equals(key(p), providerKey, StringComparison.Ordinal));

    public Task<TResult> AskAsync(TProvider provider, TRequest request, CancellationToken ct) => ask(provider, request, ct);

    public override async Task<IResult> ServeAsync(HttpContext http, string providerKey, CancellationToken ct)
    {
        TRequest? request;
        try
        {
            request = await http.Request.ReadFromJsonAsync<TRequest>(Json, ct);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return Results.Problem("The body is not a valid request.", statusCode: StatusCodes.Status400BadRequest);
        }
        if (!IsValid(request))
            return Results.Problem("The request is not valid.", statusCode: StatusCodes.Status400BadRequest);
        if (fromOutside is not null) request = fromOutside(request!);

        if (Find(http.RequestServices, providerKey) is not { } provider)
            return Results.Problem($"The {name} '{providerKey}' is declared but not registered.", statusCode: StatusCodes.Status404NotFound);
        try
        {
            return Results.Json(Clean(await ask(provider, request!, ct), request!), Json);
        }
        catch (ProviderProblemException e)
        {
            // Said on purpose, for people: the asking pool shows the detail as the answer's problem.
            return Results.Problem(e.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (UnauthorizedAccessException e)
        {
            return Results.Problem(e.Message, statusCode: StatusCodes.Status403Forbidden);
        }
        catch (ArgumentException e)
        {
            return Results.Problem(e.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}

/// <summary>
/// <c>POST /api/{prefix}/providers/{contract}/{key}</c>, mapped by the host into the module's own route group for the
/// providers its manifest declares, so the gateway routes it to the pool that runs the module. A signed-in caller of the
/// tenant is required (an access check, which menus ask for users who may have none, needs only a signed-in caller); the
/// provider checks the rest (that the caller may read the post, <c>ai.use</c>, ...).
/// </summary>
internal static class ProviderEndpoints
{
    public static void Map(IEndpointRouteBuilder group, IReadOnlyList<ModuleProvider> declared)
    {
        var served = declared.Select(p => (p.Contract, p.Key)).ToHashSet();
        Task<IResult> Serve(string contract, string key, HttpContext http, CancellationToken ct) =>
            served.Contains((contract, key)) && ProviderContract.All.TryGetValue(contract, out var definition)
                ? definition.ServeAsync(http, key, ct)
                : Task.FromResult(Results.Problem($"This module provides no {contract} '{key}'.", statusCode: StatusCodes.Status404NotFound));

        group.MapPost("/providers/{contract}/{key}", (string contract, string key, HttpContext http, CancellationToken ct) =>
                Serve(contract, key, http, ct))
            .RequireAuthorization()
            .ExcludeFromDescription();
        // The literal segment wins over {contract}: this route alone runs without a tenant.
        if (declared.Any(p => p.Contract == ProviderContracts.ModuleAccess))
            group.MapPost($"/providers/{ProviderContracts.ModuleAccess}/{{key}}", (string key, HttpContext http, CancellationToken ct) =>
                    Serve(ProviderContracts.ModuleAccess, key, http, ct))
                .TenantOptional()
                .RequireAuthorization()
                .ExcludeFromDescription();
    }
}
