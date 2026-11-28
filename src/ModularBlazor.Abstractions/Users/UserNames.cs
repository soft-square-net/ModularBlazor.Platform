namespace soft.square.net.ModularBlazor.Abstractions.Users;

/// <summary>
/// Display names for the user ids a page holds (the host provides it; modules inject it). Names come from the WebApi's
/// <c>POST /api/identity/users/names</c>, which returns members of the current tenant only.
/// </summary>
public interface IUserNameService
{
    /// <summary>
    /// The names of the ids that have one, by id. An id that is missing from the answer has no name the user may see
    /// (or names cannot be read just now): show the id, or a word such as "unknown user". It does not throw when the
    /// server cannot answer. Ask for all of a page's ids in one call; answers are kept for a few minutes.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> ResolveAsync(IEnumerable<string?> userIds, CancellationToken ct = default);
}
