namespace soft.square.net.ModularBlazor.Abstractions.Users;

/// <summary>
/// Members of the signed-in user's tenant, for user fields and pickers (the host provides it; modules inject it). It
/// reads the WebApi's <c>POST /api/identity/users/search</c>: joined members only (suspended ones marked), email
/// addresses only when the user holds <c>users.email.read</c>.
/// </summary>
public interface IUserSearchService
{
    /// <summary>A page of members whose name (or, for users who may see them, email address) contains <paramref name="query"/>.</summary>
    /// <exception cref="UserSearchException">The server could not answer (shown as "could not load").</exception>
    Task<UserSearchResult> SearchAsync(string? query, int skip, int take, CancellationToken ct = default);

    /// <summary>
    /// The members with these ids, by id: what a form shows for its saved values. An id that is missing is not a member
    /// (any more) or cannot be read just now; show it as an unknown user. Kept for a few minutes. Does not throw.
    /// </summary>
    Task<IReadOnlyDictionary<string, UserItem>> ResolveAsync(IEnumerable<string?> userIds, CancellationToken ct = default);
}

/// <summary>One member as user fields show them.</summary>
/// <param name="UserId">The stored value (the token's <c>sub</c>).</param>
/// <param name="Email">Null unless the user may see addresses.</param>
/// <param name="Status">"Active" or "Suspended".</param>
public sealed record UserItem(string UserId, string DisplayName, string? Email = null, string Status = UserItem.Active)
{
    public const string Active = "Active";
    public const string Suspended = "Suspended";

    /// <summary>Changes with their picture; null without one (<see cref="IUserAvatars"/>).</summary>
    public string? AvatarVersion { get; init; }

    public bool IsSuspended => string.Equals(Status, Suspended, StringComparison.OrdinalIgnoreCase);
}

/// <param name="EmailsIncluded">The user may see addresses: the search also matches them.</param>
public sealed record UserSearchResult(IReadOnlyList<UserItem> Items, bool HasMore, bool EmailsIncluded);

public sealed class UserSearchException(string message, Exception? inner = null) : Exception(message, inner);
