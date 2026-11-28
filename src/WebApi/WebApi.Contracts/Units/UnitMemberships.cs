namespace soft.square.net.WebApi.Contracts.Units;

/// <summary>An organization unit a user is a member of.</summary>
/// <param name="UnitId">The id exactly as it was asked for (as the work-item events write it).</param>
/// <param name="Titles">The unit's name by language (<c>en</c>, <c>ar</c>), when the provider has one.</param>
public sealed record MemberUnit(string UnitId, IReadOnlyDictionary<string, string>? Titles = null);

/// <summary>
/// Who is a member of which organization unit. Implemented by a runtime module (Organization) and registered in that
/// module's own services, scoped; the host resolves it from the module's container, in a tenant scope, for each call, and
/// keeps nothing of it. When no loaded module registers one, or more than one does, nobody is a member of anything.
/// <para>Rules, which the callers rely on to show items to members:</para>
/// <list type="bullet">
/// <item><b>Current</b> members only: the membership has started and has not ended.</item>
/// <item><b>Direct</b> members only: of the unit itself, never of its ancestors or descendants.</item>
/// <item>Only the current tenant's units, from the module's own data. A unit id the provider does not know, or can't
/// read, has no members.</item>
/// </list>
/// A membership is not a permission: it grants no right to open or change anything.
/// </summary>
public interface IUnitMembershipSource
{
    /// <summary>Those of <paramref name="unitIds"/> the user is a current direct member of.</summary>
    Task<IReadOnlyList<MemberUnit>> MemberOfAsync(string userId, IReadOnlyCollection<string> unitIds, CancellationToken ct);

    /// <summary>The user ids (token subjects) of the unit's current direct members.</summary>
    Task<IReadOnlyList<string>> MembersAsync(string unitId, CancellationToken ct);
}

/// <summary>
/// The host service over the loaded <see cref="IUnitMembershipSource"/> (scoped; the current scope's tenant). It never
/// throws for the provider's sake: without a provider, without a tenant or when the provider fails, the answers are empty.
/// <para>It sees the modules loaded on this replica, so the providing module must be loaded in every pool that asks.</para>
/// </summary>
public interface IUnitMemberships
{
    /// <summary>
    /// Those of <paramref name="unitIds"/> the user is a current direct member of; only ids that were asked for.
    /// Take the ids from your own data, never from a client.
    /// </summary>
    Task<IReadOnlyList<MemberUnit>> MemberOfAsync(string userId, IReadOnlyCollection<string> unitIds, CancellationToken ct = default);

    /// <summary>The user ids of the unit's current direct members.</summary>
    Task<IReadOnlyList<string>> MembersAsync(string unitId, CancellationToken ct = default);
}
