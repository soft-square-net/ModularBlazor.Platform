using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Trends;
using soft.square.net.WebApi.Lookups;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Providers;

/// <summary>A provider an active module declares (from the catalog: nothing is loaded to know it).</summary>
internal sealed record DeclaredProvider(string ModuleId, string RoutePrefix, string Key);

/// <summary>Who provides a contract.</summary>
internal interface IProviderDirectory
{
    Task<IReadOnlyList<DeclaredProvider>> ListAsync(string contract, CancellationToken ct);
}

/// <summary>The providers declared by the modules whose desired state is Active, in any pool.</summary>
internal sealed class CatalogProviderDirectory(ModuleRuntime runtime) : IProviderDirectory
{
    public async Task<IReadOnlyList<DeclaredProvider>> ListAsync(string contract, CancellationToken ct) =>
    [
        .. (await runtime.ListAsync(ct))
            .Where(s => s.Module.DesiredState == ModuleState.Active)
            .SelectMany(s => s.Module.Providers
                .Where(p => string.Equals(p.Contract, contract, StringComparison.Ordinal))
                .Select(p => new DeclaredProvider(s.Module.Id, s.Module.RoutePrefix, p.Key)))
    ];
}

/// <summary>
/// The module copies loaded on this replica, under leases so a copy cannot be released while a provider of it answers
/// (the same leases as lookups). A copy being released is forgotten first, and its release waits for running calls.
/// </summary>
internal sealed class ProviderRegistry : IModuleLifecycleObserver
{
    private readonly ConcurrentDictionary<IServiceProvider, LookupRegistry.Entry> _entries = new(ReferenceEqualityComparer.Instance);
    private readonly ConcurrentDictionary<string, LookupRegistry.Entry> _current = new(StringComparer.OrdinalIgnoreCase);

    public void Loaded(string moduleId, IServiceProvider moduleServices)
    {
        var entry = new LookupRegistry.Entry(moduleId, moduleId, moduleServices);
        _entries[moduleServices] = entry;
        _current[moduleId] = entry; // a swap loads the new copy before the old one is released
    }

    public async Task ReleasingAsync(string moduleId, IServiceProvider moduleServices)
    {
        if (!_entries.TryRemove(moduleServices, out var entry)) return;
        _current.TryRemove(new KeyValuePair<string, LookupRegistry.Entry>(moduleId, entry));
        await entry.CloseAsync(TimeSpan.FromSeconds(30));
    }

    public LookupRegistry.Lease? Acquire(string moduleId) =>
        _current.TryGetValue(moduleId, out var entry) ? entry.TryAcquire() : null;
}

/// <summary>Settings of the provider calls (<c>Providers:*</c>).</summary>
internal sealed class ProviderOptions
{
    /// <summary>How long one provider may take, a call over HTTP included.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How long one module may take for one operation of a configuration pack (an install saves a lot).</summary>
    public TimeSpan PackTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The internal address that reaches every pool (never the public gateway from outside), for providers of modules
    /// that are not loaded on this replica. Unset: <c>Lookups:RemoteBaseUrl</c>; unset too, those providers don't answer.
    /// </summary>
    public string? RemoteBaseUrl { get; set; }
}

/// <summary>
/// Asks every provider of a contract that an active module declares, at the same time, each in its own way:
/// <list type="bullet">
/// <item>The module is loaded and active on this replica: in process, in a scope of the module layered over the caller's
/// host scope (same tenant and user), after the module is ready for the tenant.</item>
/// <item>Otherwise over HTTP to <see cref="ProviderOptions.RemoteBaseUrl"/>, as the caller (their Authorization header)
/// and with the tenant header. Without a caller (background work) such a provider cannot be asked and doesn't answer.</item>
/// </list>
/// Every failure is an answer with a problem; only the caller's own cancellation throws. The problem says why in words
/// for people: the message of a <see cref="ProviderProblemException"/> the provider threw (in process), or the
/// <c>detail</c> (else <c>title</c>) of the ProblemDetails its pool answered (over HTTP); any other exception is logged
/// and only "It failed." is told, so internals never reach the desk.
/// </summary>
internal sealed class ModuleProviders(
    IProviderDirectory directory,
    ProviderRegistry registry,
    ModuleEndpointDataSource endpoints,
    IOptions<ModuleRuntimeOptions> runtimeOptions,
    IOptions<ProviderOptions> options,
    ITenantContext tenantContext,
    IServiceProvider hostScope,
    IHttpContextAccessor accessor,
    IHttpClientFactory httpClients,
    IConfiguration configuration,
    ILogger<ModuleProviders> log)
{
    public const string HttpClientName = "providers";

    public async Task<IReadOnlyList<ProviderAnswer<TResult>>> AskAllAsync<TProvider, TRequest, TResult>(
        ProviderContract<TProvider, TRequest, TResult> contract, TRequest request, CancellationToken ct)
        where TProvider : class where TRequest : class where TResult : class
    {
        if (!contract.IsValid(request)) throw new ArgumentException($"The {contract.Name} request is not valid.", nameof(request));
        var providers = (await directory.ListAsync(contract.Name, ct))
            .OrderBy(p => p.ModuleId, StringComparer.Ordinal).ThenBy(p => p.Key, StringComparer.Ordinal).ToArray();
        if (providers.Length == 0) return [];

        if (tenantContext.Tenant is not { } tenant)
            return [.. providers.Select(p => new ProviderAnswer<TResult>(p.ModuleId, p.Key) { Problem = "There is no tenant to ask for." })];

        return await Task.WhenAll(providers.Select(p => AskAsync(contract, p, tenant, request, options.Value.Timeout, ct)));
    }

    /// <summary>The providers of a contract that active modules declare.</summary>
    public Task<IReadOnlyList<DeclaredProvider>> DeclaredAsync(string contract, CancellationToken ct) => directory.ListAsync(contract, ct);

    /// <summary>Asks one declared provider (a step of an exchange that goes module by module).</summary>
    public async Task<ProviderAnswer<TResult>> AskOneAsync<TProvider, TRequest, TResult>(
        ProviderContract<TProvider, TRequest, TResult> contract, DeclaredProvider provider, TRequest request, TimeSpan timeout,
        CancellationToken ct)
        where TProvider : class where TRequest : class where TResult : class
    {
        if (!contract.IsValid(request)) throw new ArgumentException($"The {contract.Name} request is not valid.", nameof(request));
        return tenantContext.Tenant is { } tenant
            ? await AskAsync(contract, provider, tenant, request, timeout, ct)
            : new ProviderAnswer<TResult>(provider.ModuleId, provider.Key) { Problem = "There is no tenant to ask for." };
    }

    /// <summary>
    /// Asks one declared provider whether or not the request has a tenant: for a contract whose answer needs none (a
    /// module's access check reads the module's own data, which a central service keeps across tenants).
    /// </summary>
    public Task<ProviderAnswer<TResult>> AskWithOrWithoutTenantAsync<TProvider, TRequest, TResult>(
        ProviderContract<TProvider, TRequest, TResult> contract, DeclaredProvider provider, TRequest request, TimeSpan timeout,
        CancellationToken ct)
        where TProvider : class where TRequest : class where TResult : class
    {
        if (!contract.IsValid(request)) throw new ArgumentException($"The {contract.Name} request is not valid.", nameof(request));
        return AskAsync(contract, provider, tenantContext.Tenant, request, timeout, ct);
    }

    private async Task<ProviderAnswer<TResult>> AskAsync<TProvider, TRequest, TResult>(
        ProviderContract<TProvider, TRequest, TResult> contract, DeclaredProvider provider, TenantInfo? tenant, TRequest request,
        TimeSpan timeout, CancellationToken ct)
        where TProvider : class where TRequest : class where TResult : class
    {
        var answer = new ProviderAnswer<TResult>(provider.ModuleId, provider.Key);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            using var lease = registry.Acquire(provider.ModuleId);
            var (result, problem) = lease is not null && IsServedHere(provider.ModuleId)
                ? await LocalAsync(contract, lease.Services, provider, tenant, request, limit.Token)
                : await RemoteAsync(contract, provider, tenant, request, limit.Token);
            if (problem is not null) return answer with { Problem = problem };
            return contract.Clean(result, request) is { } clean
                ? answer with { Result = clean }
                : answer with { Problem = "It gave an answer that cannot be read." };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return answer with { Problem = $"It did not answer within {timeout.TotalSeconds:0} seconds." };
        }
        catch (ProviderProblemException e)
        {
            // Said on purpose, for people: shown as it is (it is already in the caller's language).
            log.LogInformation(e, "The {Contract} {Key} of module {Module} could not answer: {Problem}", contract.Name, provider.Key,
                provider.ModuleId, e.Message);
            return answer with { Problem = e.Message };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning(e, "The {Contract} {Key} of module {Module} failed", contract.Name, provider.Key, provider.ModuleId);
            return answer with { Problem = "It failed." };
        }
    }

    private bool IsServedHere(string moduleId) =>
        endpoints.IsRouted(moduleId) || runtimeOptions.Value.Role == ModuleRole.Worker;

    private async Task<(TResult? Result, string? Problem)> LocalAsync<TProvider, TRequest, TResult>(
        ProviderContract<TProvider, TRequest, TResult> contract, IServiceProvider module, DeclaredProvider declared,
        TenantInfo? tenant, TRequest request, CancellationToken ct)
        where TProvider : class where TRequest : class where TResult : class
    {
        // The module's database must be migrated for the tenant before it is read.
        if (tenant is not null && hostScope.GetService<ModuleTenantInitializer>() is { } initializer)
            await initializer.ReadyAsync(declared.ModuleId, tenant).WaitAsync(ct);

        IServiceProvider services;
        IAsyncDisposable owner;
        if (module is ModuleScope root)
        {
            var scope = root.CreateScopeOver(hostScope); // the caller's tenant and user
            (services, owner) = (scope, scope);
        }
        else
        {
            var scope = tenant is null ? module.CreateAsyncScope() : module.CreateTenantScope(tenant);
            (services, owner) = (scope.ServiceProvider, scope);
        }
        await using (owner)
        {
            if (contract.Find(services, declared.Key) is not { } provider)
                return (null, $"Module '{declared.ModuleId}' declares it but does not register it.");
            try
            {
                return (await contract.AskAsync(provider, request, ct).WaitAsync(ct), null);
            }
            catch (UnauthorizedAccessException)
            {
                return (null, "It refused the caller.");
            }
        }
    }

    private async Task<(TResult? Result, string? Problem)> RemoteAsync<TProvider, TRequest, TResult>(
        ProviderContract<TProvider, TRequest, TResult> contract, DeclaredProvider declared, TenantInfo? tenant, TRequest request, CancellationToken ct)
        where TProvider : class where TRequest : class where TResult : class
    {
        var baseUrl = options.Value.RemoteBaseUrl is { Length: > 0 } own ? own : configuration["Lookups:RemoteBaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
            return (null, "Its module is not active on this replica, and Providers:RemoteBaseUrl is not set.");
        var authorization = accessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(authorization))
            return (null, "Its module runs in another pool, and there is no caller to ask as.");

        var routeBase = runtimeOptions.Value.RoutePrefix.Trim('/');
        var url = new Uri(new Uri(baseUrl.TrimEnd('/') + "/"),
            $"{routeBase}/{declared.RoutePrefix}/{ProviderContracts.Path(contract.Name, declared.Key)}");
        using var message = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(request, options: ProviderContract.Json)
        };
        message.Headers.TryAddWithoutValidation("Authorization", authorization);
        if (tenant is not null) message.Headers.TryAddWithoutValidation(TenancyNames.Header, tenant.Id);
        // The other pool answers in the caller's language: its problems (a ProviderProblemException's message) are shown.
        if (CultureInfo.CurrentUICulture.Name is { Length: > 0 } culture)
            message.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(culture));

        HttpResponseMessage response;
        try
        {
            response = await httpClients.CreateClient(HttpClientName).SendAsync(message, ct);
        }
        catch (HttpRequestException e)
        {
            return (null, $"It could not be reached ({e.Message}).");
        }
        using (response)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.NotFound: return (null, "No pool serves it.");
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden: return (null, "It refused the caller.");
            }
            if (!response.IsSuccessStatusCode)
                return (null, await ProblemTextAsync(response, ct) ?? $"It answered HTTP {(int)response.StatusCode}.");
            try
            {
                return (await response.Content.ReadFromJsonAsync<TResult>(ProviderContract.Json, ct), null);
            }
            catch (JsonException)
            {
                return (null, "It gave an answer that cannot be read.");
            }
        }
    }

    /// <summary>The longest ProblemDetails body read from another pool.</summary>
    private const int MaxProblemBytes = 64 * 1024;

    /// <summary>
    /// The <c>detail</c> of the ProblemDetails a pool answered (else its <c>title</c>), e.g. the message of a
    /// <see cref="ProviderProblemException"/>; null when the body is not a ProblemDetails or says nothing.
    /// </summary>
    internal static async Task<string?> ProblemTextAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentType?.MediaType is not ("application/problem+json" or "application/json")) return null;
        if (response.Content.Headers.ContentLength > MaxProblemBytes) return null;
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[MaxProblemBytes];
            var length = 0;
            int read;
            while (length < buffer.Length && (read = await body.ReadAsync(buffer.AsMemory(length), ct)) > 0) length += read;
            if (length == buffer.Length && await body.ReadAsync(new byte[1], ct) > 0) return null; // too long to be a problem
            using var json = JsonDocument.Parse(buffer.AsMemory(0, length));
            if (json.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var name in (ReadOnlySpan<string>)["detail", "title"])
            {
                if (json.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    && value.GetString() is { } text && !string.IsNullOrWhiteSpace(text))
                    return ProviderProblemException.Shown(text);
            }
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed class PublishChecks(ModuleProviders providers) : IPublishChecks
{
    public async Task<PublishCheckOutcome> CheckAsync(PublishCheckRequest request, CancellationToken ct = default) =>
        new(await providers.AskAllAsync(ProviderContract.PublishCheck, request, ct));
}

internal sealed class KeywordSuggesters(ModuleProviders providers) : IKeywordSuggesters
{
    public Task<IReadOnlyList<ProviderAnswer<IReadOnlyList<KeywordSuggestion>>>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct = default) =>
        providers.AskAllAsync(ProviderContract.KeywordSuggester, request, ct);
}

internal sealed class TrendSources(ModuleProviders providers) : ITrendSources
{
    public Task<IReadOnlyList<ProviderAnswer<IReadOnlyList<Trend>>>> TrendsAsync(TrendRequest request, CancellationToken ct = default) =>
        providers.AskAllAsync(ProviderContract.TrendSource, request, ct);
}

/// <summary>
/// The active modules that declare an access check. Menus ask often (every signed-in user, at load and now and then), and
/// reading the catalog takes the module store's lock, so it is read at most every half minute.
/// </summary>
internal sealed class ModuleAccessDirectory(IProviderDirectory directory, TimeProvider clock, ILogger<ModuleAccessDirectory> log)
{
    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile Snapshot _last = new([], DateTimeOffset.MinValue);

    public async Task<IReadOnlyList<DeclaredProvider>> ListAsync(CancellationToken ct)
    {
        if (Fresh(_last)) return _last.Providers;
        await _gate.WaitAsync(ct);
        try
        {
            if (Fresh(_last)) return _last.Providers;
            try
            {
                _last = new(await directory.ListAsync(ProviderContracts.ModuleAccess, ct), clock.GetUtcNow());
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Keep the last list and read again next time.
                log.LogWarning(e, "The modules' access checks could not be listed");
            }
            return _last.Providers;
        }
        finally { _gate.Release(); }
    }

    private bool Fresh(Snapshot last) => clock.GetUtcNow() - last.ReadAt < Refresh;

    private sealed record Snapshot(IReadOnlyList<DeclaredProvider> Providers, DateTimeOffset ReadAt);
}

internal sealed class ModuleAccessChecks(ModuleProviders providers, ModuleAccessDirectory directory, IOptions<ProviderOptions> options)
    : IModuleAccessChecks
{
    /// <summary>A menu waits for these, so they get less time than a publish check.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    public async Task<IReadOnlyList<ProviderAnswer<ModuleAccessResult>>> AskAsync(IReadOnlyCollection<string> moduleIds, CancellationToken ct = default)
    {
        if (moduleIds.Count == 0) return [];
        var wanted = moduleIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var timeout = options.Value.Timeout < Patience ? options.Value.Timeout : Patience;
        return await Task.WhenAll((await directory.ListAsync(ct))
            .Where(p => wanted.Contains(p.ModuleId))
            .Select(p => providers.AskWithOrWithoutTenantAsync(ProviderContract.ModuleAccess, p, new ModuleAccessRequest(), timeout, ct)));
    }
}
