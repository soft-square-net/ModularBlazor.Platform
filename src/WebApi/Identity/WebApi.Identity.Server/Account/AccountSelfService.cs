using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using soft.square.net.WebApi.Identity.Server.Admin;
using soft.square.net.WebApi.Identity.Server.Auth;
using soft.square.net.WebApi.Identity.Server.Data;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Account;

/// <summary>The signed-in user's account, the same in every tenant.</summary>
/// <param name="Language">The language they chose, or null.</param>
public sealed record AccountProfile(string UserId, string? Email, string? DisplayName, string? Language, string? AvatarVersion);

/// <summary>null leaves a value as it is.</summary>
public sealed record AccountProfileInput(string? DisplayName, string? Language);

/// <summary>The signed-in user in one tenant.</summary>
/// <param name="DisplayName">The tenant's own name for them; null: the account's name is used.</param>
/// <param name="EffectiveName">What the tenant shows: <paramref name="DisplayName"/>, else the account's.</param>
/// <param name="JobTitle">Set by a tenant admin.</param>
/// <param name="PhoneNumber">Null while acting as the member, unless they share it.</param>
/// <param name="CanEditName">False when the tenant turned self-editing of names off.</param>
/// <param name="IsTenantAdmin">The membership manages the tenant's members. Tenant roles are not in the token, so an app
/// asks here what to show; the admin API still checks every call itself.</param>
public sealed record MemberProfile(string Tenant, string TenantName, string? DisplayName, string? EffectiveName, string? JobTitle,
    string? PhoneNumber, bool SharePhone, bool CanEditName, bool IsTenantAdmin);

/// <summary>null leaves a value as it is, "" clears it (a cleared name falls back to the account's).</summary>
public sealed record MemberProfileSelfInput(string? DisplayName, string? PhoneNumber, bool? SharePhone);

/// <summary>
/// The self-service account API (<c>/api/account/me</c>). The user is always the token's <c>sub</c>, never a parameter,
/// and a tenant's profile only with a token for that tenant and an active membership. While acting as another member
/// (impersonation) everything can be read but nothing written, and a private phone number stays hidden. Passwords are
/// not here: they are changed on <c>/Account/ChangePassword</c>, so they never pass through the app.
/// </summary>
public static class AccountSelfService
{
    public const string Policy = "identity-account";

    public static void AddAccountSelfService(this IServiceCollection services) =>
        services.AddAuthorizationBuilder().AddPolicy(Policy, p => p
            .AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
            .RequireAuthenticatedUser()
            // A user's token for the apps; never a service token for this service's own APIs.
            .RequireAssertion(context => context.User.HasAudience(IdentityClaims.Audience)));

    public static void MapAccountSelfService(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/account/me")
            .RequireAuthorization(Policy)
            .WithTags("My account")
            .AddEndpointFilter(async (context, next) =>
            {
                try { return await next(context); }
                catch (MembershipException e) { return e.ToResult(); }
            });

        me.MapGet("", GetAsync);
        me.MapPut("", PutAsync);
        me.MapGet("/tenants/{tenant}", GetMemberAsync);
        me.MapPut("/tenants/{tenant}", PutMemberAsync);
    }

    internal static bool IsActing(ClaimsPrincipal caller) => caller.FindFirst(ImpersonationNames.ActorClaim) is not null;

    internal static IResult ActingRefused => Results.Problem("While acting as another member, their profile can't be changed.",
        statusCode: StatusCodes.Status403Forbidden);

    /// <summary>The caller's account, while it may still be used.</summary>
    internal static async Task<ApplicationUser?> UserAsync(ClaimsPrincipal caller, UserManager<ApplicationUser> users) =>
        caller.GetClaim(Claims.Subject) is { } sub && await users.FindByIdAsync(sub) is { } user && !await users.IsLockedOutAsync(user)
            ? user : null;

    internal static IResult NoAccount => Results.Problem("No account for this token.", statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> GetAsync(ClaimsPrincipal caller, UserManager<ApplicationUser> users) =>
        await UserAsync(caller, users) is { } user ? Results.Ok(View(user)) : NoAccount;

    internal static AccountProfile View(ApplicationUser user) => new(user.Id, user.Email, user.DisplayName, user.Language, user.AvatarVersion);

    private static async Task<IResult> PutAsync(AccountProfileInput input, ClaimsPrincipal caller, UserManager<ApplicationUser> users,
        IdentityDb db, IOptions<RequestLocalizationOptions> localization, CancellationToken ct)
    {
        if (IsActing(caller)) return ActingRefused;
        if (await UserAsync(caller, users) is not { } user) return NoAccount;

        if (input.Language is { } language)
        {
            var supported = localization.Value.SupportedUICultures?.FirstOrDefault(c => c.Name.Equals(language.Trim(), StringComparison.OrdinalIgnoreCase));
            if (supported is null) throw new MembershipException(StatusCodes.Status400BadRequest, "language", "This language is not available.");
            user.Language = supported.Name;
        }

        if (input.DisplayName is { } value)
        {
            var name = ProfileRules.Name(value)
                ?? throw new MembershipException(StatusCodes.Status400BadRequest, "displayName", "Enter your name.");
            if (name != user.DisplayName)
            {
                await KeepLockedNamesAsync(db, user, ct);
                user.DisplayName = name;
            }
        }

        // The same context, so the kept names are saved with the account or not at all.
        var saved = await users.UpdateAsync(user);
        if (!saved.Succeeded)
            return Results.Problem(string.Join(" ", saved.Errors.Select(e => e.Description)), statusCode: StatusCodes.Status409Conflict);
        return Results.Ok(View(user));
    }

    /// <summary>
    /// A tenant without self-editing of names keeps showing the name it shows now: where it uses the account's name, the
    /// old one becomes that tenant's own before the account's changes.
    /// </summary>
    private static async Task KeepLockedNamesAsync(IdentityDb db, ApplicationUser user, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user.DisplayName)) return;
        var locked = await (
            from m in db.TenantMemberships
            join t in db.Tenants on m.TenantId equals t.TenantId
            where m.UserId == user.Id && !t.AllowSelfNameEdit
            select m.TenantId).ToListAsync(ct);
        if (locked.Count == 0) return;
        var profiles = await db.TenantProfiles.Where(p => p.UserId == user.Id && locked.Contains(p.TenantId)).ToListAsync(ct);
        foreach (var tenant in locked)
        {
            var profile = profiles.FirstOrDefault(p => p.TenantId == tenant);
            if (profile is null) db.TenantProfiles.Add(profile = new TenantProfile { UserId = user.Id, TenantId = tenant });
            profile.DisplayName ??= user.DisplayName;
        }
    }

    /// <summary>The route's tenant must be the token's, and the caller an active member of it.</summary>
    private static async Task<bool> IsOwnTenantAsync(ClaimsPrincipal caller, string tenant, Memberships members, CancellationToken ct) =>
        caller.GetClaim(Claims.Subject) is { } sub
        && string.Equals(caller.GetClaim(IdentityClaims.Tenant), tenant, StringComparison.Ordinal)
        && await members.IsActiveMemberAsync(tenant, sub, ct);

    private static IResult NotYourTenant => Results.Problem("Requires an active membership in this tenant (token for the same tenant).",
        statusCode: StatusCodes.Status403Forbidden);

    private static async Task<IResult> GetMemberAsync(string tenant, ClaimsPrincipal caller, UserManager<ApplicationUser> users,
        Memberships members, IdentityDb db, CancellationToken ct)
    {
        if (await UserAsync(caller, users) is not { } user) return NoAccount;
        if (!await IsOwnTenantAsync(caller, tenant, members, ct)) return NotYourTenant;
        var settings = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.TenantId == tenant, ct);
        var profile = await db.TenantProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == user.Id && p.TenantId == tenant, ct);
        return Results.Ok(View(tenant, user, settings, profile, IsActing(caller), await IsTenantAdminAsync(db, tenant, user.Id, ct)));
    }

    private static Task<bool> IsTenantAdminAsync(IdentityDb db, string tenant, string userId, CancellationToken ct) =>
        db.TenantMemberships.AnyAsync(m => m.UserId == userId && m.TenantId == tenant && m.Role == MembershipRoles.Admin, ct);

    private static MemberProfile View(string tenant, ApplicationUser user, TenantSettings? settings, TenantProfile? profile, bool acting,
        bool admin) =>
        new(tenant, settings?.DisplayName is { Length: > 0 } tenantName ? tenantName : tenant, profile?.DisplayName,
            profile?.DisplayName ?? user.DisplayName, profile?.JobTitle,
            acting && profile is not { SharePhone: true } ? null : profile?.PhoneNumber, profile?.SharePhone ?? false,
            settings?.AllowSelfNameEdit ?? true, admin);

    private static async Task<IResult> PutMemberAsync(string tenant, MemberProfileSelfInput input, ClaimsPrincipal caller,
        UserManager<ApplicationUser> users, Memberships members, IdentityDb db, CancellationToken ct)
    {
        if (IsActing(caller)) return ActingRefused;
        if (await UserAsync(caller, users) is not { } user) return NoAccount;
        if (!await IsOwnTenantAsync(caller, tenant, members, ct)) return NotYourTenant;

        var settings = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.TenantId == tenant, ct);
        var profile = await db.TenantProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id && p.TenantId == tenant, ct);
        if (profile is null) db.TenantProfiles.Add(profile = new TenantProfile { UserId = user.Id, TenantId = tenant });

        if (input.DisplayName is { } value)
        {
            var name = ProfileRules.Name(value);
            if (name != profile.DisplayName)
            {
                if (settings is { AllowSelfNameEdit: false })
                    return Results.Problem("This organisation manages its members' names. Ask an administrator.", statusCode: StatusCodes.Status403Forbidden);
                profile.DisplayName = name;
            }
        }
        if (input.PhoneNumber is { } phone) profile.PhoneNumber = ProfileRules.Phone(phone);
        if (input.SharePhone is { } share) profile.SharePhone = share;

        await db.SaveChangesAsync(ct);
        return Results.Ok(View(tenant, user, settings, profile, acting: false, await IsTenantAdminAsync(db, tenant, user.Id, ct)));
    }
}
