using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Identity.Server.Data;

namespace soft.square.net.WebApi.Identity.Server.Admin;

/// <summary>A one-time link to <c>/Account/SetPassword</c>, for an account that has no password yet.</summary>
/// <param name="Url">The whole link, token included: show it to the admin who asked, never log it.</param>
/// <param name="ExpiresAt">When the token stops working (<see cref="IdentityServerOptions.SetPasswordLinkLifetime"/>).</param>
public sealed record SetPasswordLink(string Url, DateTimeOffset ExpiresAt);

/// <summary>
/// The password-reset token provider of this service: ASP.NET Identity's data-protection token, with its own lifetime
/// (<see cref="IdentityServerOptions.SetPasswordLinkLifetime"/>, not the 1 day of the default provider). The token holds
/// the account's security stamp, so it works once: setting the password changes the stamp, and so does issuing a
/// newer link.
/// </summary>
public sealed class SetPasswordTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<SetPasswordTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<ApplicationUser>> logger)
    : DataProtectorTokenProvider<ApplicationUser>(dataProtectionProvider, options, logger)
{
    public const string ProviderName = "SetPassword";
}

public sealed class SetPasswordTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public SetPasswordTokenProviderOptions()
    {
        Name = "SetPasswordDataProtectorTokenProvider";
        TokenLifespan = IdentityServerOptions.DefaultSetPasswordLinkLifetime;
    }
}

/// <summary>
/// Set-password links: an invitation that creates an account answers with one (the account has no password, and no
/// email is sent yet: TODO send the invitation email with this link), and an admin can ask for a fresh one later.
/// Who may ask is checked by the endpoints; this class keeps the rules of the data:
/// <list type="bullet">
/// <item>only for an account without a password: a link never replaces a password someone already chose;</item>
/// <item>for a tenant (<see cref="ForMemberAsync"/>): only a member of that tenant, and, unless a platform admin asks,
/// only an account that belongs to no other tenant and holds no platform role. Whoever sets the password owns the
/// account and every invitation on it, so one tenant's admin must not be able to take over another tenant's invitee.</item>
/// </list>
/// A new link ends the earlier ones (the security stamp changes).
/// </summary>
public sealed class SetPasswordLinks(IdentityDb db, UserManager<ApplicationUser> users, TimeProvider time,
    IOptions<IdentityServerOptions> options, IOptions<SetPasswordTokenProviderOptions> tokens)
{
    public const string PagePath = "/Account/SetPassword";

    /// <summary>A link for the new account an invitation just created.</summary>
    public async Task<SetPasswordLink> ForNewAccountAsync(string userId, HttpRequest request)
    {
        var user = await users.FindByIdAsync(userId) ?? throw MembershipException.NotFound($"No account '{userId}'.");
        return await CreateAsync(user, request);
    }

    /// <summary>A fresh link for a member of <paramref name="tenant"/> without a password.</summary>
    /// <param name="platformAdmin">The caller is a platform admin: the account may belong to other tenants as well.</param>
    public async Task<SetPasswordLink> ForMemberAsync(string tenant, string userId, bool platformAdmin, HttpRequest request, CancellationToken ct)
    {
        if (!await db.TenantMemberships.AnyAsync(m => m.UserId == userId && m.TenantId == tenant, ct))
            throw MembershipException.NotFound($"'{userId}' is not a member of '{tenant}'.");
        var user = await users.FindByIdAsync(userId) ?? throw MembershipException.NotFound($"No account '{userId}'.");
        EnsureNoPassword(user);
        if (!platformAdmin)
        {
            if (await db.TenantMemberships.AnyAsync(m => m.UserId == userId && m.TenantId != tenant, ct))
                throw new MembershipException(StatusCodes.Status409Conflict, "other_tenants",
                    "The account belongs to other tenants as well; a platform admin can issue its link.", userId);
            if ((await users.GetRolesAsync(user)).Count > 0)
                throw new MembershipException(StatusCodes.Status409Conflict, "platform_role",
                    "The account holds a platform role; a platform admin can issue its link.", userId);
        }
        return await CreateAsync(user, request);
    }

    /// <summary>A fresh link for any account without a password (platform admins, on the service API).</summary>
    public async Task<SetPasswordLink> ForAccountAsync(string userId, HttpRequest request)
    {
        var user = await users.FindByIdAsync(userId) ?? throw MembershipException.NotFound($"No account '{userId}'.");
        EnsureNoPassword(user);
        return await CreateAsync(user, request);
    }

    /// <summary>The token of a link as the page receives it (base64url), back to Identity's own form.</summary>
    public static string? DecodeToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token)); }
        catch (FormatException) { return null; }
    }

    private static void EnsureNoPassword(ApplicationUser user)
    {
        if (user.PasswordHash is not null)
            throw new MembershipException(StatusCodes.Status409Conflict, "has_password",
                "The account has a password already; a set-password link is only for an account that never set one.", user.Id);
    }

    private async Task<SetPasswordLink> CreateAsync(ApplicationUser user, HttpRequest request)
    {
        // A new stamp ends every earlier link of this account.
        var stamped = await users.UpdateSecurityStampAsync(user);
        if (!stamped.Succeeded)
            throw new MembershipException(StatusCodes.Status400BadRequest, stamped.Errors.First().Code, string.Join(" ", stamped.Errors.Select(e => e.Description)));
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var expires = time.GetUtcNow() + tokens.Value.TokenLifespan;
        var url = QueryHelpers.AddQueryString(BaseUrl(request) + PagePath.TrimStart('/'), new Dictionary<string, string?>
        {
            ["userId"] = user.Id,
            ["token"] = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token)),
        });
        return new SetPasswordLink(url, expires);
    }

    /// <summary>The service's public URL (the issuer) with a trailing slash; else the request's own, for a lab without one.</summary>
    private string BaseUrl(HttpRequest request)
    {
        var issuer = options.Value.Issuer?.AbsoluteUri ?? $"{request.Scheme}://{request.Host}{request.PathBase}";
        return issuer.EndsWith('/') ? issuer : issuer + "/";
    }
}

public static class SetPasswordLinkRegistration
{
    /// <summary>
    /// The set-password links: call after <c>AddIdentity(...)</c>. Makes <see cref="SetPasswordTokenProvider"/> the
    /// password-reset provider, with <see cref="IdentityServerOptions.SetPasswordLinkLifetime"/>.
    /// </summary>
    public static IdentityBuilder AddSetPasswordLinks(this IdentityBuilder identity)
    {
        identity.AddTokenProvider<SetPasswordTokenProvider>(SetPasswordTokenProvider.ProviderName);
        identity.Services.Configure<IdentityOptions>(o => o.Tokens.PasswordResetTokenProvider = SetPasswordTokenProvider.ProviderName);
        identity.Services.AddOptions<SetPasswordTokenProviderOptions>()
            .Configure<IOptions<IdentityServerOptions>>((o, server) => o.TokenLifespan = server.Value.SetPasswordLinkLifetime);
        identity.Services.AddScoped<SetPasswordLinks>();
        return identity;
    }
}
