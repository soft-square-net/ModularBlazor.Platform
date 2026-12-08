using System.Text.RegularExpressions;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.Core.Mail;

/// <param name="Kind">The kind (<c>{module}.{what}</c>); the client shows its name from <c>mail.kind.{kind}</c>.</param>
/// <param name="Off">The member turned it off.</param>
public sealed record MailKindChoice(string Kind, bool Off);

/// <summary>A member's mail choices in the tenant.</summary>
/// <param name="AllOff">Every kind that is not essential is off.</param>
/// <param name="Kinds">The kinds the member got, could get, or turned off; essential kinds are never listed.</param>
public sealed record MailPreferencesDto(bool AllOff, IReadOnlyList<MailKindChoice> Kinds);

/// <summary>
/// A member's choice of the mail they get (scoped): each kind of message that is not essential can be turned off, or
/// all of them at once. The queue skips them (<see cref="MailSkipReasons.OptedOut"/>).
/// </summary>
public sealed partial class MailPreferences(MailDb db, ITenantContext tenant, TimeProvider time)
{
    public const int MaxKinds = 100;

    /// <summary>Kinds every member may turn off even before getting one: messages sent from the mail page.</summary>
    public static readonly IReadOnlyList<string> KnownKinds = [MailEndpoints.ManualKind];

    public async Task<MailPreferencesDto> GetAsync(string userId, CancellationToken ct)
    {
        var off = await db.OptOuts.AsNoTracking().Where(o => o.UserId == userId).Select(o => o.Kind).ToListAsync(ct);
        var received = await db.Messages.AsNoTracking().Where(m => m.UserId == userId && !m.Essential).Select(m => m.Kind).Distinct().ToListAsync(ct);
        var kinds = KnownKinds.Concat(received).Concat(off.Where(k => k != MailOptOut.AllKinds))
            .Where(k => k != MailEndpoints.TestKind).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return new MailPreferencesDto(off.Contains(MailOptOut.AllKinds), kinds.Select(k => new MailKindChoice(k, off.Contains(k))).ToList());
    }

    /// <summary>Replaces the member's choices; returns the problem when <paramref name="input"/> is not valid.</summary>
    public async Task<string?> SetAsync(string userId, MailPreferencesDto input, CancellationToken ct)
    {
        var off = (input.Kinds ?? []).Where(k => k.Off).Select(k => k.Kind?.Trim() ?? "").Distinct(StringComparer.Ordinal).ToList();
        if (off.Count > MaxKinds) return $"At most {MaxKinds} kinds.";
        if (off.FirstOrDefault(k => k.Length is 0 or > MailMessage.MaxKind || !KindPattern().IsMatch(k)) is { } bad)
            return $"'{bad}' is not a kind of message.";
        if (input.AllOff) off.Add(MailOptOut.AllKinds);

        var existing = await db.OptOuts.Where(o => o.UserId == userId).ToListAsync(ct);
        db.OptOuts.RemoveRange(existing.Where(o => !off.Contains(o.Kind)));
        var now = time.GetUtcNow();
        foreach (var kind in off.Where(k => existing.All(o => o.Kind != k)))
            db.OptOuts.Add(new MailOptOut { TenantId = tenant.Required.Id, UserId = userId, Kind = kind, CreatedAt = now });
        await db.SaveChangesAsync(ct);
        return null;
    }

    [GeneratedRegex("^[a-z0-9]+(?:[.-][a-z0-9]+)*$")]
    private static partial Regex KindPattern();
}

/// <summary>
/// /api/mail/preferences: the caller's own mail choices in the tenant. No permission: every signed-in member has them.
/// While acting as another member, reads show that member's choices and writes are refused (403).
/// </summary>
public sealed class MailPreferencesEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("preferences", async (IAccessScopes access, MailPreferences preferences, CancellationToken ct) =>
                access.UserId is { } me ? Results.Ok(await preferences.GetAsync(me, ct)) : Results.Unauthorized())
            .RequireAuthorization()
            .Produces<MailPreferencesDto>()
            .WithName("Mail_GetPreferences")
            .WithSummary("The caller's mail choices: which kinds of message they turned off.");

        app.MapPut("preferences", async (MailPreferencesDto input, IAccessScopes access, MailPreferences preferences, CancellationToken ct) =>
            {
                if (access.UserId is not { } me) return Results.Unauthorized();
                if (access.IsActing)
                    return Results.Problem("While acting as another member, their mail choices can't be changed.", statusCode: StatusCodes.Status403Forbidden,
                        title: "Acting");
                if (await preferences.SetAsync(me, input, ct) is { } problem)
                    return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest, title: "Bad mail choices");
                return Results.Ok(await preferences.GetAsync(me, ct));
            })
            .RequireAuthorization()
            .Produces<MailPreferencesDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("Mail_SetPreferences")
            .WithSummary("Replaces the caller's mail choices (essential messages, such as security notices, are always sent).");
    }
}
