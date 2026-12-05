using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;

namespace soft.square.net.WebApi.Security;

/// <summary>One <c>Access:DevGrants:N</c> entry: these permissions for the account with this email, in this tenant.</summary>
internal sealed class DevGrant
{
    public string Tenant { get; set; } = "";
    public string Email { get; set; } = "";

    /// <summary>Permission names; <c>module.*</c> means every permission a module declares (e.g. <c>content.*</c>).</summary>
    public List<string> Permissions { get; set; } = [];

    public string Scope { get; set; } = AccessScope.Tenant;
}

/// <summary>
/// Development only: grants that a dev setup (a module playground, the lab) needs from the start, by email, because
/// seeded accounts get random user ids. They are written to the grant store as ordinary grants with the source
/// <c>dev</c> (visible and revocable like any other):
/// <list type="bullet">
/// <item>when the platform starts (<see cref="DevGrantStartup"/>): each email is looked up in its tenant through the
/// host's members client, so "Act as" and user pickers find people who have never signed in;</item>
/// <item>when a configured account calls the API (<see cref="DevGrantSeeder"/>), for setups without a members client or
/// accounts the identity service did not have yet at startup.</item>
/// </list>
/// Permissions of modules that are not installed yet are granted once they are. A grant revoked by hand is written again
/// on the next start. Never registered outside Development.
/// </summary>
internal sealed class DevGrants(IConfiguration configuration, ILogger<DevGrants> log)
{
    public const string Source = "dev";

    public IReadOnlyList<DevGrant> Entries { get; } = configuration.GetSection("Access:DevGrants").Get<List<DevGrant>>() ?? [];

    // (tenant, user, permission, scope) already ensured by this process.
    private readonly ConcurrentDictionary<(string, string, string, string), bool> _ensured = new();

    public IReadOnlyList<DevGrant> For(string tenantId, string email) =>
        Entries.Where(e => e.Tenant.Equals(tenantId, StringComparison.OrdinalIgnoreCase)
                           && e.Email.Equals(email, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Writes the grants of <paramref name="entries"/> that <paramref name="userId"/> does not hold yet; returns how many.</summary>
    public async Task<int> EnsureAsync(string tenantId, string userId, string email, IReadOnlyList<DevGrant> entries,
        IPermissionCatalog catalog, IGrantStore store, CancellationToken ct)
    {
        var known = (await catalog.ListAsync(ct)).SelectMany(s => s.Permissions).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var wanted = entries
            .SelectMany(e => e.Permissions.SelectMany(p => Expand(p, known)).Select(p => (Permission: p, e.Scope)))
            .Where(w => !PlatformPermissions.IsPlatform(w.Permission) || w.Permission == PlatformPermissions.GrantsManage)
            .Distinct()
            .Where(w => !_ensured.ContainsKey((tenantId, userId, w.Permission, w.Scope)))
            .ToList();
        if (wanted.Count == 0) return 0;

        var held = await store.ListAsync(userId, source: null, ct);
        var written = 0;
        foreach (var (permission, scope) in wanted)
        {
            if (!held.Any(g => g.Permission == permission && g.Scope == scope && g.ValidTo is null))
            {
                await store.AddAsync(new NewGrant(userId, permission, scope), Source, ct);
                written++;
                log.LogInformation("Dev grant: {Permission} ({Scope}) for {Email} in {Tenant}.", permission, scope, email, tenantId);
            }
            _ensured[(tenantId, userId, permission, scope)] = true;
        }
        return written;
    }

    private static IEnumerable<string> Expand(string pattern, HashSet<string> known) =>
        pattern.EndsWith(".*", StringComparison.Ordinal)
            ? known.Where(k => k.StartsWith(pattern[..^1], StringComparison.Ordinal))
            : [pattern];
}

/// <summary>Writes <see cref="DevGrants"/> for a configured account when it calls the API in its tenant. Runs after tenant resolution.</summary>
internal sealed class DevGrantSeeder(RequestDelegate next, DevGrants grants, ILogger<DevGrantSeeder> log)
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenant, IPermissionCatalog catalog, IGrantStore store)
    {
        if (grants.Entries.Count > 0 && context.User.Identity?.IsAuthenticated == true && tenant.TenantId is { } tenantId
            && context.User.FindFirst(PlatformClaims.Email)?.Value is { Length: > 0 } email
            && context.User.FindFirst(PlatformClaims.Subject)?.Value is { Length: > 0 } userId)
        {
            var entries = grants.For(tenantId, email);
            if (entries.Count > 0)
            {
                try
                {
                    await grants.EnsureAsync(tenantId, userId, email, entries, catalog, store, context.RequestAborted);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.LogWarning(e, "Dev grants for {Email} in {Tenant} could not be written.", email, tenantId);
                }
            }
        }
        await next(context);
    }
}

/// <summary>Finds a tenant member's user id by email address, for <see cref="DevGrantStartup"/>.</summary>
internal interface IDevGrantAccounts
{
    /// <summary>False when this host has no way to look people up (no members client): only the sign-in path applies.</summary>
    bool CanLookUp { get; }

    /// <summary>The user id, or null when the tenant has no such member (yet).</summary>
    /// <exception cref="UserNamesUnavailableException">The identity service can't be asked (not configured, refused, down).</exception>
    Task<string?> FindAsync(string tenantId, string email, CancellationToken ct);
}

/// <summary>
/// <see cref="IDevGrantAccounts"/> through the identity service's member search, with the host's members client
/// (<c>Auth:Members:ClientSecret</c>; email addresses included), matching the whole address.
/// </summary>
internal sealed class IdentityServiceDevGrantAccounts(IHttpClientFactory clients, MembersClientTokens tokens, IConfiguration configuration)
    : IDevGrantAccounts
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public bool CanLookUp => tokens.IsConfigured && IdentityServiceAddress.Of(configuration) is not null;

    public async Task<string?> FindAsync(string tenantId, string email, CancellationToken ct)
    {
        var baseUrl = IdentityServiceAddress.Of(configuration) ?? throw new UserNamesUnavailableException("Auth:Authority is not set");
        if (!tokens.IsConfigured) throw new UserNamesUnavailableException("Auth:Members:ClientSecret is not set");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var token = await tokens.GetAsync(baseUrl, ct) ?? throw new UserNamesUnavailableException("the members client got no token");
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, $"api/service/tenants/{Uri.EscapeDataString(tenantId)}/member-search"))
            {
                Content = JsonContent.Create(new { q = email, skip = 0, take = 20, includeEmails = true }, options: Json),
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            HttpResponseMessage response;
            try { response = await clients.CreateClient(IdentityServiceUserNames.HttpClientName).SendAsync(message, ct); }
            catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                throw new UserNamesUnavailableException("the identity service did not answer", e);
            }
            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) { tokens.Forget(); continue; }
                if (!response.IsSuccessStatusCode)
                    throw new UserNamesUnavailableException($"the identity service answered {(int)response.StatusCode}");
                Page? page;
                try { page = await response.Content.ReadFromJsonAsync<Page>(Json, ct); }
                catch (JsonException e) { throw new UserNamesUnavailableException("the identity service sent an answer that is not a member list", e); }
                return page?.Items?.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.UserId)
                    && string.Equals(i.Email?.Trim(), email.Trim(), StringComparison.OrdinalIgnoreCase))?.UserId;
            }
        }
        throw new UserNamesUnavailableException("the identity service refused the members client");
    }

    private sealed record Page(List<Item>? Items);

    private sealed record Item(string? UserId, string? Email);
}

/// <summary>
/// Writes <see cref="DevGrants"/> when the platform starts, without waiting for the people to sign in: once the tenant
/// directory has loaded, each configured email is looked up in its tenant and its grants are written. Emails the identity
/// service can't answer for yet (it starts after this host, or seeds accounts later) are tried again with a growing pause,
/// for <see cref="RetryFor"/>; after that the sign-in path (<see cref="DevGrantSeeder"/>) still covers them. Each module
/// loaded later runs another pass, so <c>module.*</c> patterns pick up its permissions.
/// </summary>
internal sealed class DevGrantStartup(DevGrants grants, IDevGrantAccounts accounts, IServiceProvider services, ITenantDirectory directory,
    ILogger<DevGrantStartup> log) : BackgroundService, IModuleLifecycleObserver
{
    public static readonly TimeSpan RetryFor = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _signal = new(0);
    private readonly ConcurrentDictionary<(string Tenant, string Email), string> _userIds = new();

    /// <summary>Test hook: the first pause between attempts (doubles up to a minute).</summary>
    internal TimeSpan FirstPause { get; init; } = TimeSpan.FromSeconds(3);

    public void Loaded(string moduleId, IServiceProvider moduleServices) => _signal.Release();

    public Task ReleasingAsync(string moduleId, IServiceProvider moduleServices) => Task.CompletedTask;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (grants.Entries.Count == 0) return;
        if (!accounts.CanLookUp)
        {
            log.LogInformation("Access:DevGrants are written when each account first calls the API: set Auth:Members:ClientSecret "
                + "(and Auth:Authority) to write them at startup.");
            return;
        }
        if (directory is Tenancy.TenantDirectory loading) await loading.Ready.WaitAsync(stoppingToken);

        var started = DateTimeOffset.UtcNow;
        var pause = FirstPause;
        while (!stoppingToken.IsCancellationRequested)
        {
            bool done;
            try { done = await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                log.LogWarning(e, "Dev grants could not be written at startup; trying again.");
                done = false;
            }

            if (!done && DateTimeOffset.UtcNow - started < RetryFor)
            {
                await WaitAsync(pause, stoppingToken);
                pause = TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, TimeSpan.FromMinutes(1).Ticks));
                continue;
            }
            if (!done)
                log.LogWarning("Some Access:DevGrants accounts were not found within {Minutes} minutes; they get their grants when they first call the API.",
                    RetryFor.TotalMinutes);
            // Until shutdown: one more pass per batch of modules loaded (their permissions for module.* patterns).
            await _signal.WaitAsync(stoppingToken);
            while (_signal.CurrentCount > 0) await _signal.WaitAsync(stoppingToken);
        }
    }

    private async Task WaitAsync(TimeSpan pause, CancellationToken ct)
    {
        // A module load wakes it early too: the grants may now include its permissions.
        try { await _signal.WaitAsync(pause, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    /// <summary>One pass over every entry; true when every account was found and its grants are written.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        var done = true;
        foreach (var group in grants.Entries.GroupBy(e => (Tenant: e.Tenant.Trim().ToLowerInvariant(), Email: e.Email.Trim().ToLowerInvariant())))
        {
            if (directory.Find(group.Key.Tenant) is not { IsActive: true } tenant)
            {
                // Not provisioned (or active) yet: tried again, like an account the identity service doesn't have yet.
                log.LogDebug("Access:DevGrants names tenant {Tenant}, which is not an active tenant here (yet).", group.Key.Tenant);
                done = false;
                continue;
            }
            try
            {
                if (!_userIds.TryGetValue(group.Key, out var userId))
                {
                    if (await accounts.FindAsync(tenant.Id, group.Key.Email, ct) is not { } found)
                    {
                        log.LogDebug("Access:DevGrants: {Email} is not a member of {Tenant} yet.", group.Key.Email, tenant.Id);
                        done = false;
                        continue;
                    }
                    userId = _userIds[group.Key] = found;
                }
                await using var scope = services.CreateTenantScope(tenant);
                await grants.EnsureAsync(tenant.Id, userId, group.Key.Email, [.. group], scope.ServiceProvider.GetRequiredService<IPermissionCatalog>(),
                    scope.ServiceProvider.GetRequiredService<IGrantStore>(), ct);
            }
            catch (UserNamesUnavailableException e)
            {
                log.LogDebug("Access:DevGrants: {Email} in {Tenant} can't be looked up yet: {Reason}", group.Key.Email, tenant.Id, e.Message);
                done = false;
            }
        }
        return done;
    }

    public override void Dispose()
    {
        _signal.Dispose();
        base.Dispose();
    }
}
