namespace soft.square.net.WebApi.Contracts.Security;

/// <summary>Permissions of the user search (declared by the identity core module).</summary>
public static class UserPermissions
{
    /// <summary>
    /// See members' email addresses in the user picker, and find members by address. Held through a tenant grant (for
    /// example by editors and admins); never while acting as another user.
    /// </summary>
    public const string EmailRead = "users.email.read";
}

/// <summary>
/// The body of <c>POST /api/identity/users/search</c>: a search by name (and by email address for callers who may see
/// them), a page at a time; or, with <see cref="Ids"/>, the members with these ids (a form's saved values).
/// </summary>
public sealed record UserSearchRequest(string? Q = null, int Skip = 0, int Take = 20, IReadOnlyList<string>? Ids = null)
{
    public const int MaxTake = 50;
    public const int MaxIds = 200;
    public const int MaxQueryLength = 100;
}

/// <summary>A member of the tenant as the user picker shows them.</summary>
/// <param name="Email">Only for callers who hold <see cref="UserPermissions.EmailRead"/>; otherwise null.</param>
/// <param name="Status"><see cref="UserStatuses.Active"/> or <see cref="UserStatuses.Suspended"/> (joined, then suspended).</param>
public sealed record UserSummary(string UserId, string DisplayName, string? Email, string Status)
{
    /// <summary>Changes with their picture; null without one.</summary>
    public string? AvatarVersion { get; init; }
}

public static class UserStatuses
{
    public const string Active = "Active";
    public const string Suspended = "Suspended";
}

/// <param name="HasMore">More members after this page.</param>
/// <param name="EmailsIncluded">The caller may see addresses, and the answer has them.</param>
public sealed record UserSearchPage(IReadOnlyList<UserSummary> Items, bool HasMore, bool EmailsIncluded);

/// <summary>
/// Members of the current tenant, for user pickers, from the identity service (a host service). Invitations are never
/// found. Email addresses are in the answer only when the caller holds <see cref="UserPermissions.EmailRead"/> and the
/// host has its members client; otherwise it asks with the caller's own token and gets names only. Like
/// <see cref="IUserNames"/> it works inside a request only.
/// </summary>
public interface IUserSearch
{
    /// <exception cref="ArgumentException">The request is outside the limits of <see cref="UserSearchRequest"/>.</exception>
    /// <exception cref="UnauthorizedAccessException">The caller is not an active member of the tenant.</exception>
    /// <exception cref="UserNamesUnavailableException">No identity service is configured, or it did not answer.</exception>
    Task<UserSearchPage> SearchAsync(UserSearchRequest request, CancellationToken ct = default);
}
