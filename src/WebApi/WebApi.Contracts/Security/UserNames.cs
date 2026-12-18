namespace soft.square.net.WebApi.Contracts.Security;

/// <summary>A person's name as others in the tenant see it. Nothing else about them.</summary>
public sealed record UserDisplayName(string UserId, string DisplayName)
{
    /// <summary>Changes with their picture; null without one (the identity service serves it, see IUserAvatars).</summary>
    public string? AvatarVersion { get; init; }
}

/// <summary>The body of <c>POST /api/identity/users/names</c>.</summary>
public sealed record UserNamesRequest(IReadOnlyList<string> Ids);

/// <summary>
/// Display names of members of the current tenant, from the identity service (a host service). It asks as the current
/// request's caller, with their own token, and the identity service decides what they may see: an id that is unknown,
/// not a member of the tenant (or only invited), or has no display name is simply absent. It works inside a request
/// only: background code has no caller and gets <see cref="UserNamesUnavailableException"/>.
/// </summary>
public interface IUserNames
{
    /// <summary>The most ids of one call.</summary>
    public const int MaxIds = 200;

    /// <exception cref="ArgumentException">More than <see cref="MaxIds"/> different ids.</exception>
    /// <exception cref="UnauthorizedAccessException">The caller is not an active member of the tenant.</exception>
    /// <exception cref="UserNamesUnavailableException">No identity service is configured, or it did not answer.</exception>
    Task<IReadOnlyList<UserDisplayName>> ResolveAsync(IReadOnlyCollection<string> userIds, CancellationToken ct = default);
}

public sealed class UserNamesUnavailableException(string reason, Exception? inner = null)
    : Exception($"User names are not available: {reason}.", inner);
