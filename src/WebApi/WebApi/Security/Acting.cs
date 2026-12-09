using System.Collections.Concurrent;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// The loaded module that owns impersonation sessions (<see cref="IActingSessionSource"/>). Like
/// <see cref="UnitMembershipSources"/>, only its container is kept, forgotten before it is disposed, and every call
/// resolves the source in a tenant scope of the module. Answers are cached per session for <see cref="CacheFor"/>, so an
/// ended session stops working on every replica within that time (and its tokens expire within minutes anyway).
/// </summary>
internal sealed class ActingSessionSources(ILogger<ActingSessionSources> log, IServiceProvider services, TimeProvider clock)
    : IModuleLifecycleObserver
{
    private readonly ConcurrentDictionary<string, IServiceProvider> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<ActingSessionQuery, (ActingSessionStatus Status, DateTimeOffset Until)> _cache = new();

    internal TimeSpan CacheFor { get; set; } = TimeSpan.FromSeconds(15);

    internal TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    public void Loaded(string moduleId, IServiceProvider moduleServices)
    {
        if (moduleServices.GetService<IServiceProviderIsService>()?.IsService(typeof(IActingSessionSource)) != true) return;
        _modules[moduleId] = moduleServices;
        _cache.Clear();
        if (_modules.Count > 1)
            log.LogWarning("Modules {Modules} all own impersonation sessions; every impersonated token is refused until only one does",
                string.Join(", ", _modules.Keys));
    }

    public Task ReleasingAsync(string moduleId, IServiceProvider moduleServices)
    {
        _modules.TryRemove(new KeyValuePair<string, IServiceProvider>(moduleId, moduleServices));
        _cache.Clear();
        return Task.CompletedTask;
    }

    /// <summary>Whether the session is active; inactive when there is no single source, it fails or it is too slow.</summary>
    public async Task<ActingSessionStatus> CheckAsync(TenantInfo tenant, ActingSessionQuery query, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (_cache.TryGetValue(query, out var cached) && cached.Until > now)
            return cached.Status.Active && cached.Status.ExpiresAt <= now ? ActingSessionStatus.Inactive : cached.Status;

        var status = await AskAsync(tenant, (source, token) => source.CheckAsync(query, token), ActingSessionStatus.Inactive, ct);
        if (status.Active && status.ExpiresAt is { } expires && expires <= now) status = ActingSessionStatus.Inactive;
        if (_cache.Count > 10_000) _cache.Clear();
        _cache[query] = (status, now + CacheFor);
        return status;
    }

    /// <summary>Records a write; false when it could not be recorded (logged as an error).</summary>
    public async Task<bool> RecordAsync(TenantInfo tenant, ActingWrite write, CancellationToken ct)
    {
        var recorded = await AskAsync(tenant, async (source, token) => { await source.RecordWriteAsync(write, token); return true; }, false, ct);
        if (!recorded)
            log.LogError("A write made by {Actor} acting as {Target} in {Tenant} ({Method} {Path} -> {Status}, {Correlation}) was not recorded",
                write.ActorId, write.TargetUserId, write.TenantId, write.Method, write.Path, write.StatusCode, write.CorrelationId);
        return recorded;
    }

    /// <summary>Forgets every cached answer (tests; a module that ends a session on this replica may ask too).</summary>
    internal void Forget() => _cache.Clear();

    private async Task<T> AskAsync<T>(TenantInfo tenant, Func<IActingSessionSource, CancellationToken, Task<T>> ask, T none, CancellationToken ct)
    {
        var modules = _modules.ToArray();
        if (modules.Length != 1) return none;
        var (moduleId, module) = modules[0];
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(Timeout);
            if (services.GetService<ModuleTenantInitializer>() is { } initializer)
                await initializer.ReadyAsync(moduleId, tenant).WaitAsync(limit.Token);
            await using var scope = module.CreateTenantScope(tenant);
            return scope.ServiceProvider.GetService<IActingSessionSource>() is { } source
                ? await ask(source, limit.Token).WaitAsync(limit.Token)
                : none;
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Module {Module} could not answer about an impersonation session", moduleId);
            return none;
        }
    }
}

/// <summary>
/// The permissions nobody holds while acting: every platform permission, every <c>impersonation.*</c> permission and the
/// module permissions declared <see cref="PermissionDefinition.BlockedWhileActing"/> (from the catalog, read again at
/// most every <see cref="Refresh"/>).
/// </summary>
internal sealed class ActingBlockedPermissions(IServiceProvider services, TimeProvider clock, ILogger<ActingBlockedPermissions> log)
{
    internal static readonly TimeSpan Refresh = TimeSpan.FromSeconds(30);

    private volatile IReadOnlySet<string> _declared = new HashSet<string>(StringComparer.Ordinal);
    private DateTimeOffset _readAt = DateTimeOffset.MinValue;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public static bool IsAlwaysBlocked(string permission) =>
        PlatformPermissions.IsPlatform(permission) || permission.StartsWith(ActingClaims.ModulePermissionPrefix, StringComparison.Ordinal);

    public async Task<bool> IsBlockedAsync(string permission, CancellationToken ct) =>
        IsAlwaysBlocked(permission) || (await DeclaredAsync(ct)).Contains(permission);

    private async Task<IReadOnlySet<string>> DeclaredAsync(CancellationToken ct)
    {
        if (clock.GetUtcNow() - _readAt < Refresh) return _declared;
        await _gate.WaitAsync(ct);
        try
        {
            if (clock.GetUtcNow() - _readAt < Refresh) return _declared;
            try
            {
                if (services.GetService<IPermissionCatalog>() is { } catalog)
                    _declared = (await catalog.ListAsync(ct)).SelectMany(m => m.Permissions)
                        .Where(p => p.BlockedWhileActing).Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
                _readAt = clock.GetUtcNow();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Keep the last list and read again on the next question; the fixed list holds meanwhile.
                log.LogWarning(e, "The permission catalog could not be read for the permissions blocked while acting");
            }
            return _declared;
        }
        finally { _gate.Release(); }
    }
}

/// <summary>
/// Runs after authentication and tenant resolution. For a token with <see cref="ActingClaims.Actor"/>: the token must
/// name its session, the request must have the token's tenant, and the session must be active (asked of the module that
/// owns sessions; refused when none is loaded). Every write (not GET, HEAD or OPTIONS) is then recorded with the actor,
/// whatever its outcome. Other requests pass untouched.
/// </summary>
internal sealed class ActingMiddleware(RequestDelegate next, ActingSessionSources sources, TimeProvider clock, ILogger<ActingMiddleware> log)
{
    public const string SessionEndedError = "acting_session_ended";

    public async Task InvokeAsync(HttpContext context, ITenantContext tenant)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true || ActingClaims.ActorOf(user) is not { } actor)
        {
            await next(context);
            return;
        }

        var target = user.FindFirst(PlatformClaims.Subject)?.Value;
        var sessionId = ActingClaims.SessionOf(user);
        if (actor.UserId.Length == 0 || string.IsNullOrEmpty(target) || sessionId is null || actor.UserId == target)
        {
            await RefuseAsync(context, 401, "The impersonation token is malformed.");
            return;
        }
        if (tenant.Tenant is not { } current || tenant.IsForeign || tenant.IsCrossTenant)
        {
            await RefuseAsync(context, 403, "An impersonation token works only in its own tenant.");
            return;
        }

        var query = new ActingSessionQuery(current.Id, sessionId, actor.UserId, target);
        var status = await sources.CheckAsync(current, query, context.RequestAborted);
        if (!status.Active)
        {
            log.LogInformation("Impersonation session {Session} ({Actor} as {Target}) is not active; request refused", sessionId, actor.UserId, target);
            await RefuseAsync(context, 401, "The impersonation session has ended.");
            return;
        }

        using var _ = log.BeginScope(new Dictionary<string, object> { ["ActingActor"] = actor.UserId, ["ActingSession"] = sessionId });
        var write = !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method) || HttpMethods.IsOptions(context.Request.Method));
        if (!write)
        {
            await next(context);
            return;
        }

        var failed = false;
        try
        {
            await next(context);
        }
        catch
        {
            failed = true; // the exception handler answers 500 after this
            throw;
        }
        finally
        {
            await sources.RecordAsync(current, new ActingWrite(current.Id, sessionId, actor.UserId, target, context.Request.Method,
                context.Request.Path.Value ?? "", context.GetEndpoint()?.DisplayName,
                failed ? StatusCodes.Status500InternalServerError : context.Response.StatusCode, context.TraceIdentifier,
                clock.GetUtcNow()), CancellationToken.None);
        }
    }

    private static Task RefuseAsync(HttpContext context, int status, string detail)
    {
        context.Response.StatusCode = status;
        if (status == 401)
            context.Response.Headers.WWWAuthenticate = $"Bearer error=\"invalid_token\", error_description=\"{detail}\"";
        return context.Response.WriteAsJsonAsync(new { type = SessionEndedError, title = detail, status },
            options: null, contentType: "application/problem+json");
    }
}
