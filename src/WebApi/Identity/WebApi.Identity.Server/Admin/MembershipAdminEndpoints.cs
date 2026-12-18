using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using soft.square.net.WebApi.Identity.Server.Auth;
using soft.square.net.WebApi.Identity.Server.Data;
using soft.square.net.WebApi.Identity.Server.Mail;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Admin;

/// <param name="HasPassword">False for an invited account that never set one (it can get a set-password link).</param>
public sealed record MemberView(string UserId, string? Email, string? DisplayName, string Status, string Role,
    string? InvitedBy, DateTimeOffset InvitedAt, DateTimeOffset? JoinedAt, bool HasPassword,
    string? JobTitle = null, string? Phone = null, string? AccountName = null);

/// <summary>A tenant admin's change to a member: null leaves a value as it is, "" clears it.</summary>
public sealed record MemberProfileInput(string? DisplayName, string? JobTitle);

/// <summary>What the tenant lets its members change about themselves.</summary>
public sealed record ProfilePolicy(bool AllowSelfNameEdit);
public sealed record TenantSettingsInput(string? DisplayName, bool RequireMfa);

public sealed record MemberNamesInput(IReadOnlyList<string>? Ids)
{
    public const int MaxIds = 200;
}

/// <summary>
/// Minimal membership admin API, called with a bearer token from this service (audience modular-webapi).
/// Allowed for the platform role, or for an active tenant-admin member whose token is for the same tenant.
/// A tenant admin sees only that tenant's memberships, never the user's other tenants. The rules of the data are in
/// <see cref="Memberships"/>, shared with the service API.
/// </summary>
public static class MembershipAdminEndpoints
{
    public const string Policy = "identity-admin";

    /// <summary>Member names: any signed-in token, also one acting as a member (that member may read the names).</summary>
    public const string NamesPolicy = "identity-member-names";

    public static void MapMembershipAdmin(this IEndpointRouteBuilder app)
    {
        var tenants = app.MapGroup("/api/admin/tenants/{tenant}")
            .RequireAuthorization(Policy)
            .WithTags("Membership admin");

        tenants.MapGet("/members", ListAsync);
        tenants.MapPost("/members", InviteAsync);
        tenants.MapPost("/members/{userId}/suspend", (string tenant, string userId, ClaimsPrincipal caller, IdentityDb db, Memberships members,
            CancellationToken ct) => SetStatusAsync(tenant, userId, MembershipStatus.Suspended, caller, db, members, ct));
        tenants.MapPost("/members/{userId}/activate", (string tenant, string userId, ClaimsPrincipal caller, IdentityDb db, Memberships members,
            CancellationToken ct) => SetStatusAsync(tenant, userId, MembershipStatus.Active, caller, db, members, ct));
        tenants.MapDelete("/members/{userId}", RemoveAsync);
        tenants.MapPut("/members/{userId}", UpdateProfileAsync);
        tenants.MapGet("/profile-policy", GetProfilePolicyAsync);
        tenants.MapPut("/profile-policy", PutProfilePolicyAsync);
        tenants.MapPost("/members/{userId}/set-password-link", SetPasswordLinkAsync);
        // Tenant security policy: platform role only.
        tenants.MapPut("/", PutTenantAsync);
    }

    /// <summary>
    /// <c>POST /api/tenants/{tenant}/user-names</c>: display names of the tenant's members, for any of its active members
    /// (token for the same tenant) or a platform admin. The WebApi calls it with its caller's own token. Not an admin
    /// API, so a token acting as a member (Act as) may call it too: the membership checked is that member's.
    /// </summary>
    public static void MapMemberNames(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/tenants/{tenant}/user-names", NamesAsync)
            .RequireAuthorization(NamesPolicy)
            .WithTags("Member names");

    private static async Task<IResult> NamesAsync(string tenant, MemberNamesInput input, ClaimsPrincipal caller, Memberships members,
        CancellationToken ct)
    {
        if (!await CanSeeNamesAsync(caller, tenant, members, ct))
            return Results.Problem("Requires an active membership in this tenant (token for the same tenant).", statusCode: StatusCodes.Status403Forbidden);
        var ids = (input.Ids ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length > MemberNamesInput.MaxIds)
            return Results.Problem($"At most {MemberNamesInput.MaxIds} ids in one call.", statusCode: StatusCodes.Status400BadRequest);
        return ids.Length == 0 ? Results.Ok(Array.Empty<MemberName>()) : Results.Ok(await members.NamesAsync(tenant, ids, ct));
    }

    /// <summary>Whether the caller may see the tenant's member names: an active member with a token for it, or a platform admin.</summary>
    internal static async Task<bool> CanSeeNamesAsync(ClaimsPrincipal caller, string tenant, Memberships members, CancellationToken ct)
    {
        if (IsPlatformAdmin(caller)) return true;
        return caller.GetClaim(Claims.Subject) is { } sub
            && string.Equals(caller.GetClaim(IdentityClaims.Tenant), tenant, StringComparison.Ordinal)
            && await members.IsActiveMemberAsync(tenant, sub, ct);
    }

    public static void AddMembershipAdmin(this IServiceCollection services)
    {
        services.AddScoped<Memberships>();
        // The invitation emails (none are queued while no mail server is configured: see AddIdentityMail).
        services.TryAddScoped<soft.square.net.WebApi.Identity.Server.Mail.IdentityMail>();
        services.AddAuthorizationBuilder().AddPolicy(Policy, p => p
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            // Never while acting as another member: an impersonated token manages no members.
            .RequireAssertion(context => context.User.FindFirst(soft.square.net.WebApi.Identity.Server.Auth.ImpersonationNames.ActorClaim) is null))
            .AddPolicy(NamesPolicy, p => p
                .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
                .RequireAuthenticatedUser());
    }

    private static IResult Denied => Results.Problem("Requires the platform-admin role or an active tenant-admin membership in this tenant (token for the same tenant).", statusCode: StatusCodes.Status403Forbidden);

    private static bool IsPlatformAdmin(ClaimsPrincipal caller) => caller.HasClaim(Claims.Role, IdentityClaims.PlatformAdmin);

    private static async Task<bool> CanAdministerAsync(ClaimsPrincipal caller, string tenant, IdentityDb db, CancellationToken ct)
    {
        if (IsPlatformAdmin(caller)) return true;
        var sub = caller.GetClaim(Claims.Subject);
        if (sub is null || !string.Equals(caller.GetClaim(IdentityClaims.Tenant), tenant, StringComparison.Ordinal)) return false;
        return await db.TenantMemberships.AnyAsync(m => m.UserId == sub && m.TenantId == tenant &&
            m.Status == MembershipStatus.Active && m.Role == MembershipRoles.Admin, ct);
    }

    private static async Task<IResult> ListAsync(string tenant, ClaimsPrincipal caller, IdentityDb db, Memberships members, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        return Results.Ok((await members.ListAsync(tenant, null, ct)).Select(View));
    }

    private static MemberView View(MemberDetails m) => new(m.UserId, m.Email, m.DisplayName, m.Status, m.Role, m.InvitedBy,
        m.InvitedAt, m.JoinedAt, m.HasPassword, m.JobTitle, m.Phone, m.AccountName);

    /// <summary>A member's name and job title in this tenant (the tenant profile; the account itself stays the user's).</summary>
    private static async Task<IResult> UpdateProfileAsync(string tenant, string userId, MemberProfileInput input, ClaimsPrincipal caller,
        IdentityDb db, Memberships members, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        try { return Results.Ok(View(await members.UpdateAsync(tenant, userId, new UpdateMember(null, input.DisplayName, input.JobTitle), ct))); }
        catch (MembershipException e) { return e.ToResult(); }
    }

    private static async Task<IResult> GetProfilePolicyAsync(string tenant, ClaimsPrincipal caller, IdentityDb db, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        var allow = await db.Tenants.AsNoTracking().Where(t => t.TenantId == tenant).Select(t => (bool?)t.AllowSelfNameEdit).FirstOrDefaultAsync(ct);
        return Results.Ok(new ProfilePolicy(allow ?? true));
    }

    private static async Task<IResult> PutProfilePolicyAsync(string tenant, ProfilePolicy input, ClaimsPrincipal caller, IdentityDb db, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        var settings = await db.Tenants.FirstOrDefaultAsync(t => t.TenantId == tenant, ct);
        if (settings is null)
        {
            if (!IsPlatformAdmin(caller)) return Results.Problem($"Tenant '{tenant}' is not known to the identity service.", statusCode: StatusCodes.Status404NotFound);
            db.Tenants.Add(settings = new TenantSettings { TenantId = tenant, DisplayName = tenant });
        }
        settings.AllowSelfNameEdit = input.AllowSelfNameEdit;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new ProfilePolicy(settings.AllowSelfNameEdit));
    }

    /// <summary>
    /// Invites an account into the tenant (status Invited until the user accepts on /Account/Invitations). An unknown
    /// email gets a new account without a password, and the answer carries its one-time set-password link for the admin
    /// to pass on; with a mail server it is also emailed (an existing account gets a note to sign in and accept).
    /// A platform admin vouches for the tenant, as for its policy (PUT): a tenant created on a WebApi after this service
    /// started (the Tenants page, an Organization tenant seed) gets its row with its first member. A tenant admin only
    /// ever administers a tenant this service knows.
    /// </summary>
    private static async Task<IResult> InviteAsync(string tenant, InviteMember input, ClaimsPrincipal caller, IdentityDb db,
        Memberships members, [FromServices] SetPasswordLinks links, [FromServices] IdentityMail mail, HttpRequest request, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        try
        {
            var invited = await members.InviteAsync(tenant, input, caller.GetClaim(Claims.Subject), ensureTenant: IsPlatformAdmin(caller), ct);
            if (invited.NewAccount) invited = invited with { SetPasswordLink = await links.ForNewAccountAsync(invited.UserId, request) };
            invited = invited with { EmailQueued = await mail.InvitedAsync(tenant, invited, request, ct) };
            return Results.Created($"/api/admin/tenants/{tenant}/members/{invited.UserId}", invited);
        }
        catch (MembershipException e) { return e.ToResult(); }
    }

    /// <summary>
    /// A fresh set-password link for a member whose account has no password yet; earlier links stop working. A tenant
    /// admin gets one only for an account that belongs to no other tenant (see <see cref="SetPasswordLinks"/>).
    /// </summary>
    private static async Task<IResult> SetPasswordLinkAsync(string tenant, string userId, ClaimsPrincipal caller, IdentityDb db,
        [FromServices] SetPasswordLinks links, [FromServices] IdentityMail mail, HttpRequest request, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        try
        {
            var link = await links.ForMemberAsync(tenant, userId, IsPlatformAdmin(caller), request, ct);
            return Results.Ok(link with { EmailQueued = await mail.SetPasswordAsync(userId, link, tenant, ct) });
        }
        catch (MembershipException e) { return e.ToResult(); }
    }

    private static async Task<IResult> SetStatusAsync(string tenant, string userId, MembershipStatus status, ClaimsPrincipal caller,
        IdentityDb db, Memberships members, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        try { return Results.Ok(await members.SetStatusAsync(tenant, userId, status, ct)); }
        catch (MembershipException e) { return e.ToResult(); }
    }

    private static async Task<IResult> RemoveAsync(string tenant, string userId, ClaimsPrincipal caller, IdentityDb db,
        Memberships members, CancellationToken ct)
    {
        if (!await CanAdministerAsync(caller, tenant, db, ct)) return Denied;
        try { return Results.Ok(await members.RemoveAsync(tenant, userId, ct)); }
        catch (MembershipException e) { return e.ToResult(); }
    }

    private static async Task<IResult> PutTenantAsync(string tenant, TenantSettingsInput input, ClaimsPrincipal caller, IdentityDb db, CancellationToken ct)
    {
        if (!IsPlatformAdmin(caller)) return Denied;
        var settings = await db.Tenants.FirstOrDefaultAsync(t => t.TenantId == tenant, ct);
        if (settings is null) db.Tenants.Add(settings = new TenantSettings { TenantId = tenant });
        settings.DisplayName = input.DisplayName ?? (settings.DisplayName.Length > 0 ? settings.DisplayName : tenant);
        settings.RequireMfa = input.RequireMfa;
        await db.SaveChangesAsync(ct);
        return Results.Ok(settings);
    }
}
