using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using soft.square.net.WebApi.Identity.Server.Admin;
using soft.square.net.WebApi.Identity.Server.Data;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Account;

/// <summary>
/// Profile pictures, one per account: the user sets their own, and the active members of a tenant see those of its
/// joined members (like their names). Pictures are never public; an app fetches them with its token.
/// </summary>
public static class AvatarEndpoints
{
    public static void MapAvatars(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/account/me/avatar")
            .RequireAuthorization(AccountSelfService.Policy)
            .WithTags("My account");
        me.MapGet("", GetOwnAsync);
        me.MapPut("", PutAsync);
        me.MapDelete("", DeleteAsync);

        app.MapGet("/api/tenants/{tenant}/avatars/{userId}", GetMemberAsync)
            .RequireAuthorization(MembershipAdminEndpoints.NamesPolicy)
            .WithTags("Member names");
    }

    private static async Task<IResult> GetOwnAsync(ClaimsPrincipal caller, IdentityDb db, HttpContext http, CancellationToken ct) =>
        caller.GetClaim(Claims.Subject) is { } sub ? await PictureAsync(db, sub, http, ct) : Results.NotFound();

    private static async Task<IResult> GetMemberAsync(string tenant, string userId, ClaimsPrincipal caller, Memberships members,
        IdentityDb db, HttpContext http, CancellationToken ct)
    {
        if (!await MembershipAdminEndpoints.CanSeeNamesAsync(caller, tenant, members, ct))
            return Results.Problem("Requires an active membership in this tenant (token for the same tenant).", statusCode: StatusCodes.Status403Forbidden);
        // Joined members only, as for names: an invitation shows nothing of an account.
        var joined = await db.TenantMemberships.AnyAsync(m => m.TenantId == tenant && m.UserId == userId
            && (m.Status == MembershipStatus.Active || (m.Status == MembershipStatus.Suspended && m.JoinedAt != null)), ct);
        return joined ? await PictureAsync(db, userId, http, ct) : Results.NotFound();
    }

    private static async Task<IResult> PictureAsync(IdentityDb db, string userId, HttpContext http, CancellationToken ct)
    {
        var picture = await db.UserAvatars.AsNoTracking().FirstOrDefaultAsync(a => a.UserId == userId, ct);
        if (picture is null) return Results.NotFound();
        // An address with the current version (?v=) never changes what it answers.
        var version = await db.Users.Where(u => u.Id == userId).Select(u => u.AvatarVersion).FirstOrDefaultAsync(ct);
        http.Response.Headers.CacheControl = version is not null && http.Request.Query["v"] == version
            ? "private, max-age=31536000, immutable"
            : "private, no-cache";
        http.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Bytes(picture.Image, AvatarImage.ContentType);
    }

    /// <summary>The body is the picture itself (JPEG, PNG or WebP).</summary>
    private static async Task<IResult> PutAsync(HttpRequest request, ClaimsPrincipal caller, UserManager<ApplicationUser> users,
        IdentityDb db, CancellationToken ct)
    {
        if (AccountSelfService.IsActing(caller)) return AccountSelfService.ActingRefused;
        if (await AccountSelfService.UserAsync(caller, users) is not { } user) return AccountSelfService.NoAccount;

        if (await ReadAsync(request, ct) is not { } upload || AvatarImage.Normalize(upload) is not { } image)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["avatar"] = [$"Send a JPEG, PNG or WebP picture of at most {AvatarImage.MaxUploadBytes / 1024 / 1024} MB."]
            });

        var picture = await db.UserAvatars.FirstOrDefaultAsync(a => a.UserId == user.Id, ct);
        if (picture is null) db.UserAvatars.Add(picture = new UserAvatar { UserId = user.Id });
        picture.Image = image;
        user.AvatarVersion = Guid.NewGuid().ToString("n")[..16];
        return await SaveAsync(users, user);
    }

    private static async Task<IResult> DeleteAsync(ClaimsPrincipal caller, UserManager<ApplicationUser> users, IdentityDb db,
        CancellationToken ct)
    {
        if (AccountSelfService.IsActing(caller)) return AccountSelfService.ActingRefused;
        if (await AccountSelfService.UserAsync(caller, users) is not { } user) return AccountSelfService.NoAccount;
        if (await db.UserAvatars.FirstOrDefaultAsync(a => a.UserId == user.Id, ct) is { } picture) db.UserAvatars.Remove(picture);
        user.AvatarVersion = null;
        return await SaveAsync(users, user);
    }

    // The same context, so the picture and the account's version are saved together or not at all.
    private static async Task<IResult> SaveAsync(UserManager<ApplicationUser> users, ApplicationUser user)
    {
        var saved = await users.UpdateAsync(user);
        return saved.Succeeded
            ? Results.Ok(AccountSelfService.View(user))
            : Results.Problem(string.Join(" ", saved.Errors.Select(e => e.Description)), statusCode: StatusCodes.Status409Conflict);
    }

    /// <summary>null: longer than a picture may be.</summary>
    private static async Task<byte[]?> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentLength > AvatarImage.MaxUploadBytes) return null;
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > AvatarImage.MaxUploadBytes) return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }
}
