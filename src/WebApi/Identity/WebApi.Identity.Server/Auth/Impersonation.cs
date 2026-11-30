using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using soft.square.net.WebApi.Identity.Server.Data;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Auth;

/// <summary>Names shared with the WebApi (keep in step with <c>ActingClaims</c> and <c>ImpersonationRoutes</c>).</summary>
public static class ImpersonationNames
{
    /// <summary>The person really acting: a JSON object <c>{"sub","name"}</c> (RFC 8693 §4.1).</summary>
    public const string ActorClaim = "act";

    /// <summary>The impersonation session the token belongs to (the WebApi module's session id).</summary>
    public const string SessionClaim = "imp_sid";

    /// <summary>The token request parameter that carries the ticket in the exchange.</summary>
    public const string TicketParameter = "impersonation_ticket";

    /// <summary>The impersonation module's scope: tickets only, a token for this service alone.</summary>
    public const string Scope = "identity.impersonate";

    /// <summary>Where tickets live: <c>AspNetUserTokens</c> of the actor, this provider, the ticket's hash as the name.</summary>
    public const string TicketProvider = "impersonation-tickets";

    public const string Policy = "identity-impersonation";
}

/// <summary>Limits of impersonation (section <c>Identity:Impersonation</c>).</summary>
public sealed class ImpersonationOptions
{
    /// <summary>How long a ticket may wait for its exchange; it is used once.</summary>
    public TimeSpan TicketLifetime { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>An impersonated access token's lifetime; never past the session's end.</summary>
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>The longest session a ticket may be asked for (the user's decision: 60 minutes).</summary>
    public TimeSpan MaxSession { get; set; } = TimeSpan.FromMinutes(60);
}

/// <summary>Asked by the WebApi's impersonation module once it has decided the actor may act as the target.</summary>
public sealed record TicketRequest(string Tenant, string ActorUserId, string TargetUserId, string SessionId, DateTimeOffset SessionExpiresAt);

/// <summary>The one-time ticket (shown once; only its hash is stored).</summary>
public sealed record TicketIssued(string Ticket, DateTimeOffset ExpiresAt, DateTimeOffset SessionExpiresAt);

/// <summary>What a stored ticket allows.</summary>
public sealed record TicketGrant(string Tenant, string TargetUserId, string SessionId, DateTimeOffset SessionExpiresAt, DateTimeOffset ExpiresAt);

public sealed class ImpersonationException(int status, string error, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Error { get; } = error;

    public IResult ToResult() => Results.Problem(statusCode: Status, title: Error, detail: Message,
        extensions: new Dictionary<string, object?> { ["error"] = Error, ["message"] = Message });
}

/// <summary>
/// Tickets for the impersonation token exchange. Who may act as whom (grants, "never higher") is the WebApi module's
/// decision; this service keeps the account rules: the target is an Active member who may sign in and has no platform
/// role, the actor is another account that is a platform admin or an Active member of the same tenant, and the session
/// ends within <see cref="ImpersonationOptions.MaxSession"/>. Tickets are stored hashed on the actor and used once.
/// </summary>
public sealed class ImpersonationTickets(IdentityDb db, UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    IOptions<ImpersonationOptions> options, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<TicketIssued> IssueAsync(TicketRequest input, CancellationToken ct)
    {
        var limits = options.Value;
        var now = clock.GetUtcNow();
        var tenant = input.Tenant?.Trim().ToLowerInvariant() ?? "";
        if (tenant.Length == 0 || string.IsNullOrWhiteSpace(input.ActorUserId) || string.IsNullOrWhiteSpace(input.TargetUserId)
            || string.IsNullOrWhiteSpace(input.SessionId) || input.SessionId.Length > 128)
            throw new ImpersonationException(400, "invalid_request", "tenant, actorUserId, targetUserId and sessionId are required.");
        if (input.ActorUserId == input.TargetUserId)
            throw new ImpersonationException(400, "same_user", "Nobody acts as themself.");
        if (input.SessionExpiresAt <= now || input.SessionExpiresAt > now + limits.MaxSession + TimeSpan.FromMinutes(1))
            throw new ImpersonationException(400, "invalid_session_end", $"The session must end within {limits.MaxSession.TotalMinutes:0} minutes from now.");

        var actor = await users.FindByIdAsync(input.ActorUserId)
            ?? throw new ImpersonationException(404, "actor_not_found", "The actor's account does not exist.");
        if (!await signIn.CanSignInAsync(actor) || await users.IsLockedOutAsync(actor))
            throw new ImpersonationException(409, "actor_locked", "The actor's account is locked or may not sign in.");
        var actorIsPlatformAdmin = (await users.GetRolesAsync(actor)).Contains(IdentityClaims.PlatformAdmin);
        if (!actorIsPlatformAdmin && !await IsActiveMemberAsync(actor.Id, tenant, ct))
            throw new ImpersonationException(403, "actor_not_member", $"The actor is not an active member of tenant '{tenant}'.");

        var target = await users.FindByIdAsync(input.TargetUserId)
            ?? throw new ImpersonationException(404, "target_not_found", "The target's account does not exist.");
        await CheckTargetAsync(target, tenant, ct);

        var secret = WebEncoders(RandomNumberGenerator.GetBytes(32));
        var expires = now + limits.TicketLifetime;
        var grant = new TicketGrant(tenant, target.Id, input.SessionId, input.SessionExpiresAt, expires);

        // Expired tickets of this actor go first; a ticket is a row of AspNetUserTokens.
        RemoveExpired(await db.UserTokens.Where(t => t.UserId == actor.Id && t.LoginProvider == ImpersonationNames.TicketProvider)
            .ToListAsync(ct), now);
        db.UserTokens.Add(new IdentityUserToken<string>
        {
            UserId = actor.Id,
            LoginProvider = ImpersonationNames.TicketProvider,
            Name = Hash(secret),
            Value = JsonSerializer.Serialize(grant, Json),
        });
        await db.SaveChangesAsync(ct);
        return new TicketIssued(secret, expires, input.SessionExpiresAt);
    }

    /// <summary>Uses a ticket of <paramref name="actorUserId"/> once; null when unknown, used or expired.</summary>
    public async Task<TicketGrant?> ConsumeAsync(string actorUserId, string ticket, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(ticket) || ticket.Length > 256) return null;
        var name = Hash(ticket);
        var row = await db.UserTokens.AsNoTracking()
            .FirstOrDefaultAsync(t => t.UserId == actorUserId && t.LoginProvider == ImpersonationNames.TicketProvider && t.Name == name, ct);
        if (row?.Value is null) return null;
        // Only the request that deletes the row uses it: a second, concurrent exchange deletes nothing.
        var deleted = await db.UserTokens
            .Where(t => t.UserId == actorUserId && t.LoginProvider == ImpersonationNames.TicketProvider && t.Name == name)
            .ExecuteDeleteAsync(ct);
        if (deleted != 1) return null;
        TicketGrant? grant;
        try { grant = JsonSerializer.Deserialize<TicketGrant>(row.Value, Json); }
        catch (JsonException) { return null; }
        return grant is not null && grant.ExpiresAt > clock.GetUtcNow() ? grant : null;
    }

    /// <summary>The target's account rules, at ticket time and again at the exchange.</summary>
    public async Task CheckTargetAsync(ApplicationUser target, string tenant, CancellationToken ct)
    {
        if (!await signIn.CanSignInAsync(target) || await users.IsLockedOutAsync(target))
            throw new ImpersonationException(409, "target_locked", "The target's account is locked or may not sign in.");
        if ((await users.GetRolesAsync(target)).Any(r => IdentityClaims.PlatformRoles.Contains(r)))
            throw new ImpersonationException(403, "target_platform_role", "A platform admin is never impersonated.");
        if (!await IsActiveMemberAsync(target.Id, tenant, ct))
            throw new ImpersonationException(403, "target_not_member", $"The target is not an active member of tenant '{tenant}'.");
    }

    private Task<bool> IsActiveMemberAsync(string userId, string tenant, CancellationToken ct) =>
        db.TenantMemberships.AsNoTracking().AnyAsync(m => m.UserId == userId && m.TenantId == tenant && m.Status == MembershipStatus.Active, ct);

    private int RemoveExpired(List<IdentityUserToken<string>> rows, DateTimeOffset now)
    {
        var removed = 0;
        foreach (var row in rows)
        {
            TicketGrant? grant = null;
            try { grant = row.Value is null ? null : JsonSerializer.Deserialize<TicketGrant>(row.Value, Json); }
            catch (JsonException) { }
            if (grant is null || grant.ExpiresAt <= now)
            {
                db.UserTokens.Remove(row);
                removed++;
            }
        }
        return removed;
    }

    internal static string Hash(string ticket) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ticket)));

    private static string WebEncoders(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// The RFC 8693 exchange at <c>connect/token</c>: the person's own access token (<c>subject_token</c>) and a ticket give
/// a short access token for the target, with <see cref="ImpersonationNames.ActorClaim"/> and
/// <see cref="ImpersonationNames.SessionClaim"/>, no refresh token, and the target's tenant.
/// </summary>
public static class ImpersonationExchange
{
    public static async Task<(ClaimsPrincipal? Principal, string? Error, string? Description)> CreateAsync(
        ClaimsPrincipal subject, string? ticket, string? clientId, IServiceProvider services, CancellationToken ct)
    {
        var options = services.GetRequiredService<IOptions<IdentityServerOptions>>().Value;
        var limits = services.GetRequiredService<IOptions<ImpersonationOptions>>().Value;
        var clock = services.GetRequiredService<TimeProvider>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var tickets = services.GetRequiredService<ImpersonationTickets>();
        var issuer = services.GetRequiredService<TokenIssuer>();
        var db = services.GetRequiredService<IdentityDb>();

        if (!string.Equals(clientId, options.BlazorClient.ClientId, StringComparison.Ordinal))
            return (null, Errors.UnauthorizedClient, "Only the app's own client may exchange tokens.");
        if (subject.FindFirst(ImpersonationNames.ActorClaim) is not null)
            return (null, Errors.InvalidGrant, "An impersonated token is never exchanged again.");
        if (!subject.HasAudience(IdentityClaims.Audience))
            return (null, Errors.InvalidGrant, "The subject token must be an access token for the WebApi.");
        var actorId = subject.GetClaim(Claims.Subject);
        if (string.IsNullOrEmpty(actorId) || string.IsNullOrEmpty(ticket))
            return (null, Errors.InvalidRequest, $"The '{ImpersonationNames.TicketParameter}' parameter is required.");

        var grant = await tickets.ConsumeAsync(actorId, ticket, ct);
        if (grant is null) return (null, Errors.InvalidGrant, "The ticket is unknown, used or expired.");
        var now = clock.GetUtcNow();
        if (grant.SessionExpiresAt <= now) return (null, Errors.InvalidGrant, "The impersonation session has ended.");

        // The actor's token is for the same tenant, or a platform admin's platform token.
        var actorTenant = subject.GetClaim(IdentityClaims.Tenant);
        var actorIsPlatformAdmin = subject.HasClaim(Claims.Role, IdentityClaims.PlatformAdmin);
        if (actorTenant is null ? !actorIsPlatformAdmin : !string.Equals(actorTenant, grant.Tenant, StringComparison.Ordinal))
            return (null, Errors.InvalidGrant, $"The subject token is not for tenant '{grant.Tenant}'.");

        var actor = await users.FindByIdAsync(actorId);
        if (actor is null || !await services.GetRequiredService<SignInManager<ApplicationUser>>().CanSignInAsync(actor) || await users.IsLockedOutAsync(actor))
            return (null, Errors.InvalidGrant, "The actor's account is locked or may not sign in.");

        // The tenant's MFA policy applies to how the actor signed in.
        var amr = TokenIssuer.ReadAmr(subject);
        var tenantRow = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.TenantId == grant.Tenant, ct);
        if (tenantRow?.RequireMfa == true && !amr.Contains("mfa"))
            return (null, Errors.AccessDenied, $"mfa_required: Tenant '{grant.Tenant}' requires multi-factor authentication of the person acting.");

        var target = await users.FindByIdAsync(grant.TargetUserId);
        if (target is null) return (null, Errors.InvalidGrant, "The target's account no longer exists.");
        try { await tickets.CheckTargetAsync(target, grant.Tenant, ct); }
        catch (ImpersonationException e) { return (null, Errors.InvalidGrant, e.Message); }

        var identity = await issuer.CreateIdentityAsync(target, grant.Tenant, amr, [IdentityClaims.ApiScope], ct);
        var actorName = subject.GetClaim(Claims.Name) ?? actor.DisplayName ?? actor.UserName;
        identity.AddClaim(new Claim(ImpersonationNames.ActorClaim,
            JsonSerializer.Serialize(new Dictionary<string, string?> { ["sub"] = actor.Id, ["name"] = actorName }), JsonClaimValueTypes.Json));
        identity.AddClaim(new Claim(ImpersonationNames.SessionClaim, grant.SessionId));
        identity.SetDestinations(TokenIssuer.GetDestinations);
        var left = grant.SessionExpiresAt - now;
        identity.SetAccessTokenLifetime(left < limits.AccessTokenLifetime ? left : limits.AccessTokenLifetime);
        return (new ClaimsPrincipal(identity), null, null);
    }
}

public static class ImpersonationEndpoints
{
    public static void AddImpersonation(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ImpersonationOptions>(configuration.GetSection("Identity:Impersonation"));
        services.AddScoped<ImpersonationTickets>();
        services.AddAuthorizationBuilder().AddPolicy(ImpersonationNames.Policy, p => p
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(context =>
            {
                var client = context.Resource is HttpContext http
                    ? http.RequestServices.GetRequiredService<IOptions<IdentityServerOptions>>().Value.ImpersonationClient.ClientId
                    : null;
                var caller = context.User;
                return client is not null
                    && caller.HasScope(ImpersonationNames.Scope)
                    && caller.HasAudience(IdentityClaims.IdentityAudience)
                    && string.Equals(caller.GetClaim(Claims.Subject), client, StringComparison.Ordinal);
            }));
    }

    /// <summary>
    /// <c>POST /api/service/impersonation/tickets</c>, for the WebApi's impersonation module only (client credentials of
    /// <c>Identity:ImpersonationClient</c>, scope <c>identity.impersonate</c>).
    /// </summary>
    public static void MapImpersonation(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/service/impersonation/tickets", async (TicketRequest input, ImpersonationTickets tickets, CancellationToken ct) =>
            {
                try { return Results.Ok(await tickets.IssueAsync(input, ct)); }
                catch (ImpersonationException e) { return e.ToResult(); }
            })
            .RequireAuthorization(ImpersonationNames.Policy)
            .WithTags("Impersonation");
    }
}
