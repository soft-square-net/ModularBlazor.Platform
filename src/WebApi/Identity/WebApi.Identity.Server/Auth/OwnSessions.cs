using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;
using soft.square.net.WebApi.Identity.Server.Data;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Auth;

/// <summary>One browser's sign-in of the person: the applications and tenants it reached.</summary>
/// <param name="LoginAt">The browser login (<see cref="LoginTime"/>); null for a sign-in made before it was recorded.</param>
/// <param name="Key">What <see cref="OwnSessions.EndAsync"/> takes.</param>
public sealed record OwnSession(string Key, long? LoginAt, DateTimeOffset? SignedInAt, DateTimeOffset? LastUsedAt,
    IReadOnlyList<string> Applications, IReadOnlyList<string> Tenants);

/// <summary>
/// Where the person is signed in: their live authorizations in every tenant, one row per browser login. Ending one
/// revokes its refresh tokens and makes that browser sign in again; an access token already issued lives out its few
/// minutes.
/// </summary>
public sealed class OwnSessions(IdentityDb db, UserManager<ApplicationUser> users, IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens, TenantAuthorizations tenantAuthorizations, SessionEnds ends)
{
    private sealed record Row(string Id, string? Tenant, long? LoginAt, string? Application, DateTime? Created, DateTime? LastUsed);

    public async Task<IReadOnlyList<OwnSession>> ListAsync(string userId, CancellationToken ct) =>
        (await RowsAsync(userId, ct))
        .GroupBy(r => r.LoginAt?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? r.Id)
        .Select(g => new OwnSession(g.Key, g.First().LoginAt,
            g.First().LoginAt is { } ticks ? new DateTimeOffset(ticks, TimeSpan.Zero) : Utc(g.Min(r => r.Created)),
            Utc(g.Max(r => r.LastUsed)),
            [.. g.Select(r => r.Application).OfType<string>().Distinct().Order(StringComparer.OrdinalIgnoreCase)],
            [.. g.Select(r => r.Tenant).OfType<string>().Distinct().Order(StringComparer.Ordinal)]))
        .OrderByDescending(s => s.LastUsedAt)
        .ToList();

    /// <summary>Ends one of the person's sign-ins (by <see cref="OwnSession.Key"/>); nothing for a key that is not theirs.</summary>
    public async Task EndAsync(string userId, string key, CancellationToken ct)
    {
        var rows = (await RowsAsync(userId, ct))
            .Where(r => (r.LoginAt?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? r.Id) == key).ToList();
        foreach (var row in rows)
        {
            await tokens.RevokeByAuthorizationIdAsync(row.Id, ct);
            if (await authorizations.FindByIdAsync(row.Id, ct) is { } authorization)
                await authorizations.TryRevokeAsync(authorization, ct);
        }
        foreach (var tenant in rows.Select(r => r.Tenant ?? SessionEnds.Platform).Distinct())
        {
            if (rows[0].LoginAt is { } login) await ends.EndLoginAsync(userId, tenant, login);
            else await ends.EndAllAsync(userId, tenant);
        }
    }

    /// <summary>
    /// Ends every sign-in, everywhere. The security stamp changes too, so other browsers' identity cookies stop
    /// validating; the caller renews this browser's cookie.
    /// </summary>
    public async Task EndAllAsync(ApplicationUser user, CancellationToken ct)
    {
        var tenants = await db.TenantMemberships.Where(m => m.UserId == user.Id).Select(m => m.TenantId).ToListAsync(ct);
        await tenantAuthorizations.RevokeAllAsync(user.Id, ct);
        foreach (var tenant in tenants.Append(SessionEnds.Platform)) await ends.EndAllAsync(user.Id, tenant);
        await users.UpdateSecurityStampAsync(user);
    }

    private async Task<List<Row>> RowsAsync(string userId, CancellationToken ct)
    {
        var rows = await db.Set<OpenIddictEntityFrameworkCoreAuthorization>()
            .Where(a => a.Subject == userId && a.Type == AuthorizationTypes.AdHoc && a.Status == Statuses.Valid)
            .Select(a => new
            {
                a.Id, a.Properties, a.CreationDate,
                Application = a.Application != null ? a.Application.DisplayName ?? a.Application.ClientId : null,
                Tokens = a.Tokens.Select(t => new { t.Type, t.Status, t.CreationDate, t.ExpirationDate }).ToList(),
            })
            .AsNoTracking()
            .ToListAsync(ct);
        var now = DateTime.UtcNow;
        var live = new List<Row>();
        foreach (var a in rows)
        {
            if (!a.Tokens.Any(t => t.Type is TokenTypeIdentifiers.AccessToken or TokenTypeIdentifiers.RefreshToken && t.Status == Statuses.Valid
                    && (t.ExpirationDate is null || t.ExpirationDate > now)))
                continue;
            var (tenant, login) = ReadProperties(a.Properties);
            live.Add(new Row(a.Id!, tenant, login, a.Application, a.CreationDate, a.Tokens.Max(t => t.CreationDate)));
        }
        return live;
    }

    private static (string? Tenant, long? LoginAt) ReadProperties(string? properties)
    {
        if (string.IsNullOrEmpty(properties)) return (null, null);
        try
        {
            using var json = JsonDocument.Parse(properties);
            var tenant = json.RootElement.TryGetProperty("tenant", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            long? login = json.RootElement.TryGetProperty(TenantAuthorizations.LoginProperty, out var l) && l.ValueKind == JsonValueKind.Number ? l.GetInt64() : null;
            return (tenant, login);
        }
        catch (JsonException) { return (null, null); }
    }

    private static DateTimeOffset? Utc(DateTime? value) =>
        value is { } v ? new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)) : null;
}
