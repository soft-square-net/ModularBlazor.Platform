namespace soft.square.net.WebApi.Modules.Core.ClientModules;

/// <summary>
/// Brings the settings a module's code declares (<see cref="InspectedPackage.Detected"/>: styles, scripts, route prefixes,
/// dependencies, layout, ...) to an installed record without losing what an admin changed. Three-way: the record keeps the
/// settings it last took from the code (<see cref="ClientModuleRecord.DetectedSettings"/>), so a setting still equal to that
/// was never edited and follows the code, and an edited one stays. List settings merge as sets: what the code added is added,
/// what the code dropped is dropped, and what the admin added or removed stays as the admin left it.
/// </summary>
internal static class ClientModuleSettingsMerge
{
    /// <param name="current">The admin's settings now.</param>
    /// <param name="previous">What the code declared when the settings were last taken from it; null for a record from before this was kept.</param>
    /// <param name="detected">What the code declares now.</param>
    /// <remarks>
    /// With no <paramref name="previous"/> nothing is known about what was edited, so single settings stay as they are and lists only
    /// gain what the code declares and they lack (nothing is removed).
    /// </remarks>
    public static ClientModuleSettings Merge(ClientModuleSettings current, ClientModuleSettings? previous, ClientModuleSettings detected)
    {
        T One<T>(Func<ClientModuleSettings, T> get) =>
            previous is not null && EqualityComparer<T>.Default.Equals(get(current), get(previous)) ? get(detected) : get(current);

        IReadOnlyList<T> Many<T>(Func<ClientModuleSettings, IReadOnlyList<T>> get, IEqualityComparer<T>? comparer = null)
        {
            comparer ??= EqualityComparer<T>.Default;
            var now = get(current);
            var declared = get(detected);
            var before = previous is null ? [] : get(previous);
            var dropped = before.Where(b => !declared.Contains(b, comparer)).ToList();
            var kept = now.Where(n => !dropped.Contains(n, comparer)).ToList();
            // Only what the code newly declares is added: an entry the admin removed stays removed while the code still declares it.
            kept.AddRange(declared.Where(d => !before.Contains(d, comparer) && !kept.Contains(d, comparer)));
            return kept;
        }

        var text = StringComparer.OrdinalIgnoreCase;
        return current with
        {
            Name = One(s => s.Name),
            Description = One(s => s.Description),
            LoadStrategy = One(s => s.LoadStrategy),
            Hidden = One(s => s.Hidden),
            RequiresAuth = One(s => s.RequiresAuth),
            RequiredRole = One(s => s.RequiredRole),
            Layout = One(s => s.Layout),
            AvailableToRoles = Many(s => s.AvailableToRoles, text),
            AvailableToTenants = Many(s => s.AvailableToTenants, text),
            RoutePrefixes = Many(s => s.RoutePrefixes, text),
            Dependencies = Many(s => s.Dependencies, text),
            Styles = Many(s => s.Styles, text),
            Scripts = Many(s => s.Scripts, text),
            Nav = Many(s => s.Nav, new NavComparer())
        };
    }

    /// <summary>Nav items are the same when title, link and order are (their title translations are a dictionary, compared by reference).</summary>
    private sealed class NavComparer : IEqualityComparer<ClientModuleNavItem>
    {
        public bool Equals(ClientModuleNavItem? a, ClientModuleNavItem? b) =>
            a is not null && b is not null && a.Title == b.Title && a.Href == b.Href && a.Order == b.Order;

        public int GetHashCode(ClientModuleNavItem n) => HashCode.Combine(n.Title, n.Href, n.Order);
    }
}
