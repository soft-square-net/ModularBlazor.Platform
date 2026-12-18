using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using soft.square.net.WebApi.Identity.Server.Data;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Auth;

/// <summary>The OpenIddict pass-through endpoints: authorize, token, userinfo and end session.</summary>
public static class ConnectEndpoints
{
    public const string AuthorizePath = "/connect/authorize";

    /// <summary>
    /// The <c>tenant</c> value that asks for a platform sign-in (a token without a tenant), for a platform role. Not a
    /// tenant id: those are slugs (lower case letters, digits and dashes).
    /// </summary>
    public const string PlatformTenant = "~platform";

    /// <summary>The request parameter that names the tenant (authorization requests, and a client-credentials request for a tenant-bound service token).</summary>
    public const string TenantParameter = "tenant";

    public static void MapConnectEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapMethods(AuthorizePath, [HttpMethods.Get, HttpMethods.Post], (Delegate)AuthorizeAsync).ExcludeFromDescription();
        app.MapPost("/connect/token", (Delegate)TokenAsync).ExcludeFromDescription();
        app.MapMethods("/connect/userinfo", [HttpMethods.Get, HttpMethods.Post], (Delegate)UserInfoAsync).ExcludeFromDescription();
        app.MapMethods("/connect/endsession", [HttpMethods.Get, HttpMethods.Post], (Delegate)EndSessionAsync).ExcludeFromDescription();
    }

    /// <summary>The tenant asked for: the <c>tenant</c> parameter, else a <c>tenant:&lt;id&gt;</c> login_hint.</summary>
    public static string? RequestedTenant(OpenIddictRequest request)
    {
        var tenant = (string?)request[IdentityClaims.Tenant];
        if (string.IsNullOrWhiteSpace(tenant) && request.LoginHint is { } hint &&
            hint.StartsWith("tenant:", StringComparison.OrdinalIgnoreCase))
            tenant = hint["tenant:".Length..];
        return string.IsNullOrWhiteSpace(tenant) ? null : tenant.Trim().ToLowerInvariant();
    }

    private static async Task<IResult> AuthorizeAsync(HttpContext context, UserManager<ApplicationUser> users, IdentityDb db,
        TokenIssuer issuer, TenantAuthorizations tenantAuthorizations, IOpenIddictApplicationManager applications, SessionEnds sessionEnds)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");
        var ct = context.RequestAborted;

        // Signed in to this identity service (cookie)? If not, or the client forces a new login, go to the login page.
        var result = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        var tooOld = request.MaxAge is { } maxAge && result.Properties?.IssuedUtc is { } issued &&
                     DateTimeOffset.UtcNow - issued > TimeSpan.FromSeconds(maxAge);
        if (!result.Succeeded || request.HasPromptValue(PromptValues.Login) || tooOld)
            return LoginAgain("The user is not signed in.");

        // The login page, then back here without prompt=login (it would loop); prompt=none can only refuse.
        IResult LoginAgain(string reason)
        {
            if (request.HasPromptValue(PromptValues.None))
                return Forbid(Errors.LoginRequired, reason);
            var parameters = ParametersOf(context.Request)
                .Where(p => p.Key != Parameters.Prompt)
                .ToList();
            var prompt = string.Join(' ', request.GetPromptValues().Remove(PromptValues.Login).Remove(PromptValues.None));
            if (prompt.Length > 0) parameters.Add(new(Parameters.Prompt, prompt));
            return Results.Challenge(
                new AuthenticationProperties { RedirectUri = context.Request.PathBase + context.Request.Path + QueryString.Create(parameters) },
                [IdentityConstants.ApplicationScheme]);
        }

        var user = await users.GetUserAsync(result.Principal);
        if (user is null)
            return Results.Challenge(new AuthenticationProperties { RedirectUri = context.Request.PathBase + context.Request.Path + context.Request.QueryString },
                [IdentityConstants.ApplicationScheme]);

        // One token = one tenant (or none, for a platform role). Ask for it, or take the only active membership, or let
        // the user pick.
        string? tenantId;
        var requested = RequestedTenant(request);
        if (requested is not null && requested != PlatformTenant) tenantId = requested;
        else
        {
            var active = await db.TenantMemberships.AsNoTracking()
                .Where(m => m.UserId == user.Id && m.Status == MembershipStatus.Active)
                .Select(m => m.TenantId).ToListAsync(ct);
            var platformRole = (await users.GetRolesAsync(user)).Any(r => IdentityClaims.PlatformRoles.Contains(r));
            var choice = ChooseTenant(requested == PlatformTenant, active, platformRole, request.HasPromptValue(PromptValues.None));
            switch (choice.Kind)
            {
                case TenantChoiceKind.Ask:
                    var returnUrl = context.Request.PathBase + context.Request.Path + QueryString.Create(ParametersOf(context.Request));
                    return Results.Redirect("/Account/SelectTenant?returnUrl=" + Uri.EscapeDataString(returnUrl));
                case TenantChoiceKind.InteractionRequired:
                    return Forbid(Errors.InteractionRequired, "Several tenants are available: pass the 'tenant' parameter.");
                default:
                    // Tenant: the only active membership. Platform: no tenant; CheckAsync refuses it without a platform role.
                    tenantId = choice.TenantId;
                    break;
            }
        }

        // An admin ended this browser's sign-in for the tenant (Sessions): it signs in again before it gets anything here.
        var loginAt = LoginTime.Read(result.Principal!);
        // (The login page signs in afresh, with a new login time; the cookie stays, so other tenants are not touched.)
        if (await sessionEnds.MustSignInAgainAsync(user, tenantId ?? SessionEnds.Platform, loginAt))
            return LoginAgain("The sign-in for this tenant was ended; sign in again.");

        var amr = TokenIssuer.ReadAmr(result.Principal!);
        if (await issuer.CheckAsync(user, tenantId, amr, ct) is { } refusal)
        {
            // The person can fix an MFA refusal here: set up two-step sign-in, or sign in again with it.
            if (refusal.Mfa == MfaStep.None || request.HasPromptValue(PromptValues.None))
                return Forbid(refusal.Error, refusal.Description);
            if (refusal.Mfa == MfaStep.SignIn) return LoginAgain(refusal.Description);
            var back = context.Request.PathBase + context.Request.Path + QueryString.Create(ParametersOf(context.Request));
            return Results.Redirect("/Account/TwoFactor?required=true&returnUrl=" + Uri.EscapeDataString(back));
        }

        if (request.GetScopes().Contains(IdentityClaims.ElsaViewScope) && request.GetScopes().Contains(IdentityClaims.ApiScope))
            return Forbid(Errors.InvalidScope, $"'{IdentityClaims.ElsaViewScope}' and '{IdentityClaims.ApiScope}' are never in one token.");
        var identity = await issuer.CreateIdentityAsync(user, tenantId, amr, request.GetScopes(), ct, IsViewer(context, request));
        var application = await applications.FindByClientIdAsync(request.ClientId!, ct)
            ?? throw new InvalidOperationException("The client application cannot be found.");
        var authorizationId = await tenantAuthorizations.CreateAsync(identity, (await applications.GetIdAsync(application, ct))!, user.Id, tenantId, ct, loginAt);
        identity.SetAuthorizationId(authorizationId);

        return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    internal static async Task<IResult> TokenAsync(HttpContext context, UserManager<ApplicationUser> users, TokenIssuer issuer,
        IOpenIddictApplicationManager applications)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");
        var ct = context.RequestAborted;

        if (request.IsClientCredentialsGrantType())
        {
            // Service clients (Elsa, workers): sub = client_id, no tenant (each call carries X-Tenant, which the host checks), unless the
            // client asks for a tenant-bound token and its own list allows it (ServiceTenantBinding).
            var application = await applications.FindByClientIdAsync(request.ClientId!, ct)
                ?? throw new InvalidOperationException("The client application cannot be found.");
            var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
            identity.SetClaim(Claims.Subject, await applications.GetClientIdAsync(application, ct))
                    .SetClaim(Claims.Name, await applications.GetDisplayNameAsync(application, ct));
            var scopes = request.GetScopes();
            // The service admin scope gets a token for this service only: never mixed with the WebApi's scopes, so one
            // token is never good for both.
            // The run viewer is a person's: no service gets its scope.
            if (scopes.Contains(IdentityClaims.ElsaViewScope))
                return Forbid(Errors.InvalidScope, $"'{IdentityClaims.ElsaViewScope}' is for signed-in users only.");
            // The ticket scope of the impersonation module, the same way: alone, for this service only.
            // The members scope of the WebApi host's members client, the same way.
            var admin = scopes.Contains(IdentityClaims.AdminScope) || scopes.Contains(ImpersonationNames.Scope) || scopes.Contains(IdentityClaims.MembersScope);
            if (admin && scopes.Length > 1)
                return Forbid(Errors.InvalidScope,
                    $"Ask for '{scopes.First(s => s is IdentityClaims.AdminScope or ImpersonationNames.Scope or IdentityClaims.MembersScope)}' alone.");
            // A tenant-bound token (see ServiceTenantBinding): the client names the tenant it acts for, and may only name one of its own list.
            if ((string?)request[TenantParameter] is { Length: > 0 } bindTo)
            {
                var allowed = ServiceTenantBinding.Allowed(await applications.GetPropertiesAsync(application, ct));
                if (ServiceTenantBinding.Refusal(bindTo, allowed, scopes) is { } refused)
                {
                    context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ConnectEndpoints))
                        .LogWarning("Client {Client} was refused a token bound to tenant {Tenant}: {Reason}", request.ClientId, bindTo, refused);
                    return Forbid(Errors.InvalidRequest, refused);
                }
                identity.SetClaim(IdentityClaims.Tenant, bindTo.Trim().ToLowerInvariant());
            }
            identity.SetScopes(scopes);
            identity.SetResources(admin ? IdentityClaims.IdentityAudience : IdentityClaims.Audience);
            identity.SetDestinations(_ => [Destinations.AccessToken]);
            return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }

        if (request.IsTokenExchangeGrantType())
        {
            // OpenIddict has validated the subject token (signature, expiry, not revoked); the rest is ours.
            var subject = (await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal;
            if (subject is null) return Forbid(Errors.InvalidGrant, "The subject token is not valid.");
            var (principal, error, description) = await ImpersonationExchange.CreateAsync(subject,
                (string?)request[ImpersonationNames.TicketParameter], request.ClientId, context.RequestServices, ct);
            return principal is null
                ? Forbid(error!, description!)
                : Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }

        if (request.IsAuthorizationCodeGrantType() || request.IsRefreshTokenGrantType())
        {
            // OpenIddict has already validated the code / refresh token and that its authorization is not revoked.
            var principal = (await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal
                ?? throw new InvalidOperationException("The token principal cannot be retrieved.");

            var user = await users.FindByIdAsync(principal.GetClaim(Claims.Subject) ?? "");
            if (user is null)
                return Forbid(Errors.InvalidGrant, "The account no longer exists.");

            // Membership, lockout and the tenant's security policy are re-checked on every refresh.
            var tenantId = principal.GetClaim(IdentityClaims.Tenant);
            var amr = TokenIssuer.ReadAmr(principal);
            if (await issuer.CheckAsync(user, tenantId, amr, ct) is { } refusal)
                return Forbid(Errors.InvalidGrant, refusal.Description);

            var identity = await issuer.CreateIdentityAsync(user, tenantId, amr, principal.GetScopes(), ct, IsViewer(context, request));
            identity.SetAuthorizationId(principal.GetAuthorizationId());
            return Results.SignIn(new ClaimsPrincipal(identity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }

        return Forbid(Errors.UnsupportedGrantType, "The grant type is not supported.");
    }

    private static bool IsViewer(HttpContext context, OpenIddictRequest request) =>
        string.Equals(request.ClientId,
            context.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityServerOptions>>().Value.ElsaViewerClient.ClientId,
            StringComparison.Ordinal);

    private static async Task<IResult> UserInfoAsync(HttpContext context, UserManager<ApplicationUser> users)
    {
        var principal = (await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal;
        var user = principal is null ? null : await users.FindByIdAsync(principal.GetClaim(Claims.Subject) ?? "");
        if (principal is null || user is null)
            return Results.Challenge(authenticationSchemes: [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);

        var claims = new Dictionary<string, object?>(StringComparer.Ordinal) { [Claims.Subject] = user.Id };
        if (principal.GetClaim(IdentityClaims.Tenant) is { } tenant) claims[IdentityClaims.Tenant] = tenant;
        if (principal.HasScope(Scopes.Profile)) claims[Claims.Name] = principal.GetClaim(Claims.Name);
        if (principal.HasScope(Scopes.Email)) claims[Claims.Email] = user.Email;
        claims[Claims.Role] = principal.GetClaims(Claims.Role);
        return Results.Ok(claims);
    }

    private static async Task<IResult> EndSessionAsync(HttpContext context)
    {
        // Ends the identity-service session; OpenIddict then redirects to the validated post_logout_redirect_uri.
        await context.SignOutAsync(IdentityConstants.ApplicationScheme);
        return Results.SignOut(new AuthenticationProperties { RedirectUri = "/" }, [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
    }

    private static IResult Forbid(string error, string description) => Results.Forbid(
        new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
        }),
        [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);

    public enum TenantChoiceKind { Tenant, Platform, Ask, InteractionRequired }

    public readonly record struct TenantChoice(TenantChoiceKind Kind, string? TenantId = null);

    /// <summary>
    /// The tenant of a sign-in that names none (or asks for the platform). A member of one tenant gets it, of several
    /// picks one (Account/SelectTenant). A platform role (platform-admin) with any membership always picks, since its
    /// platform sign-in (no tenant) is a choice of its own: taking its only tenant would leave it no way back to the
    /// platform pages (creating orgs, tenants). Silent requests (prompt=none) cannot ask: they keep the only tenant, or
    /// get interaction_required for several; an explicit platform request is always answered.
    /// </summary>
    public static TenantChoice ChooseTenant(bool platformRequested, IReadOnlyList<string> activeTenants, bool platformRole, bool silent)
    {
        if (platformRequested || activeTenants.Count == 0) return new(TenantChoiceKind.Platform);
        if (silent)
            return activeTenants.Count == 1 ? new(TenantChoiceKind.Tenant, activeTenants[0]) : new(TenantChoiceKind.InteractionRequired);
        if (activeTenants.Count == 1 && !platformRole) return new(TenantChoiceKind.Tenant, activeTenants[0]);
        return new(TenantChoiceKind.Ask);
    }

    private static List<KeyValuePair<string, StringValues>> ParametersOf(HttpRequest request) =>
        request.HasFormContentType ? [.. request.Form] : [.. request.Query];
}
