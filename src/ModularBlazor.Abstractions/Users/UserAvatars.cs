namespace soft.square.net.ModularBlazor.Abstractions.Users;

/// <summary>
/// Profile pictures (the host provides it). Pictures are not public, so they are read with the user's token and given as
/// <c>data:</c> addresses for an <c>img</c>. <see cref="UserAvatar"/> shows one, with initials when there is none.
/// </summary>
public interface IUserAvatars
{
    /// <summary>The picture of a member of the signed-in user's tenant, or null. Does not throw.</summary>
    /// <param name="version">The member's <see cref="UserItem.AvatarVersion"/>; null means they have no picture.</param>
    Task<string?> GetAsync(string userId, string? version, CancellationToken ct = default);

    /// <summary>The signed-in user's own picture, or null. Does not throw.</summary>
    Task<string?> GetOwnAsync(CancellationToken ct = default);

    /// <summary>The signed-in user's picture changed.</summary>
    event Action? Changed;
}
