using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Contracts.Decisions;

/// <summary>
/// Who may decide about one record: whoever holds <see cref="Permission"/> <b>now</b> in one of the scopes of
/// <see cref="Levels"/>, nearest first (a record's unit, then the unit above it, and so on), however they hold it: a
/// position or another standing grant, or a shift they are checked in to. A grant for the whole tenant and platform roles
/// do not count, and a rule <b>grants nothing</b>: naming a person or a scope gives nobody a right.
/// <para>
/// The levels do not limit who may answer: everyone who qualifies at any of them may, and the first answer wins. They say
/// who is <b>told</b> first (<see cref="ApproverAccess.Alerted"/>): <see cref="Named"/> when that person qualifies, else
/// everyone who qualifies at the nearest level that has anyone.
/// </para>
/// </summary>
/// <param name="Permission">The permission a person must hold.</param>
/// <param name="Levels">
/// The scopes (<c>unit:{id}</c>, <c>department:{key}</c>), nearest first. Each level is one or more scopes that are
/// equally near.
/// </param>
public sealed record ApproverRule(string Permission, IReadOnlyList<IReadOnlyList<string>> Levels)
{
    public const int MaxLevels = 16;
    public const int MaxScopes = 64;
    public const int MaxExcluded = 8;
    /// <summary>The longest permission, scope or user id.</summary>
    public const int MaxText = 200;

    /// <summary>The person told first, if they qualify. Others who qualify may still answer.</summary>
    public string? Named { get; init; }

    /// <summary>
    /// Who may never answer, whatever they hold (the requester, say, and whoever filed the request while acting as them),
    /// neither as themselves nor while acting as someone else.
    /// </summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];

    /// <summary>
    /// Whether the rule can be used: a tenant permission (not a platform one), 1 to <see cref="MaxLevels"/> levels, none
    /// empty, at most <see cref="MaxScopes"/> scopes written <c>kind:id</c> (never the tenant scope), at most
    /// <see cref="MaxExcluded"/> excluded users, no text over <see cref="MaxText"/> characters or with a line break or '|'.
    /// </summary>
    public bool IsValid() =>
        IsText(Permission) && !PlatformPermissions.IsPlatform(Permission)
        && Levels is { Count: > 0 and <= MaxLevels }
        && Levels.All(level => level is { Count: > 0 } && level.All(IsScope))
        && Levels.Sum(level => level.Count) <= MaxScopes
        && (Named is null || IsText(Named))
        && Excluded is { Count: <= MaxExcluded } && Excluded.All(IsText);

    /// <summary>Every scope of every level.</summary>
    public IReadOnlyList<string> AllScopes() => [.. Levels.SelectMany(level => level).Distinct(StringComparer.OrdinalIgnoreCase)];

    private static bool IsScope(string? scope) =>
        IsText(scope) && scope!.IndexOf(':') is > 0 and var colon && colon < scope.Length - 1;

    private static bool IsText(string? text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= MaxText && !text.Any(c => char.IsControl(c) || c == '|');
}

/// <summary>
/// Reading an <see cref="ApproverRule"/> against grants. The grants passed in may hold anything: only those of the rule's
/// permission, in its scopes and active at <c>now</c> count.
/// </summary>
public static class ApproverAccess
{
    /// <summary>The most people <see cref="Alerted"/> names.</summary>
    public const int MaxAlerted = 200;

    /// <summary>
    /// Whether <paramref name="userId"/> may answer. <paramref name="actorId"/> is the real person when the caller acts as
    /// the user (impersonation): an excluded person cannot answer through someone else either.
    /// </summary>
    public static bool Qualifies(ApproverRule rule, IEnumerable<AccessGrant> grants, string userId, DateTimeOffset now,
        string? actorId = null)
    {
        if (string.IsNullOrEmpty(userId) || !rule.IsValid() || IsExcluded(rule, userId) || IsExcluded(rule, actorId))
            return false;
        var scopes = rule.AllScopes();
        return grants.Any(g => g.UserId == userId && Counts(rule, g, scopes, now));
    }

    /// <summary>
    /// Who is told that the question waits: the named person when they qualify, else everyone who qualifies at the nearest
    /// level that has anyone (at most <see cref="MaxAlerted"/>, by user id). Empty when nobody qualifies anywhere.
    /// </summary>
    public static IReadOnlyList<string> Alerted(ApproverRule rule, IEnumerable<AccessGrant> grants, DateTimeOffset now)
    {
        if (!rule.IsValid()) return [];
        var scopes = rule.AllScopes();
        var held = grants.Where(g => !IsExcluded(rule, g.UserId) && Counts(rule, g, scopes, now)).ToArray();
        if (rule.Named is { } named && held.Any(g => g.UserId == named)) return [named];
        foreach (var level in rule.Levels)
        {
            var people = held.Where(g => level.Contains(g.Scope, StringComparer.OrdinalIgnoreCase))
                .Select(g => g.UserId).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).Take(MaxAlerted).ToArray();
            if (people.Length > 0) return people;
        }
        return [];
    }

    private static bool Counts(ApproverRule rule, AccessGrant grant, IReadOnlyList<string> scopes, DateTimeOffset now) =>
        string.Equals(grant.Permission, rule.Permission, StringComparison.Ordinal) && grant.IsActiveAt(now)
        // The tenant scope is never one of a valid rule's scopes, so a tenant-wide grant does not count.
        && scopes.Contains(grant.Scope, StringComparer.OrdinalIgnoreCase);

    private static bool IsExcluded(ApproverRule rule, string? userId) =>
        userId is not null && rule.Excluded.Contains(userId, StringComparer.OrdinalIgnoreCase);
}
