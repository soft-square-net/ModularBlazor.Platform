namespace soft.square.net.WebApi.Contracts.Mail;

/// <summary>A member's address, for sending them mail. Never show it to anyone who lacks <c>users.email.read</c>.</summary>
/// <param name="Active">An active member of the tenant (false: joined, then suspended).</param>
public sealed record MemberAddress(string UserId, string Email, string? DisplayName, bool Active);

/// <summary>
/// Members' email addresses from the identity service, asked with the host's members client (a host service). Unlike
/// <see cref="Security.IUserNames"/> it works outside requests (workers, event handlers): it is for the "mail" module,
/// which needs the address of whom it sends to. Other modules ask the mail module to send (<see cref="MailRequest"/>)
/// rather than read addresses themselves.
/// </summary>
public interface IMemberAddresses
{
    /// <summary>The most ids of one call.</summary>
    public const int MaxIds = 200;

    /// <summary>Whether the host's members client is configured (an identity service and a client secret).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// The members of <paramref name="tenantId"/> among <paramref name="userIds"/> who have an address: joined members,
    /// active or suspended. An id that is unknown, not a member, only invited or without an address is absent.
    /// </summary>
    /// <exception cref="ArgumentException">More than <see cref="MaxIds"/> different ids.</exception>
    /// <exception cref="Security.UserNamesUnavailableException">The members client is not configured, or the identity service did not answer.</exception>
    Task<IReadOnlyList<MemberAddress>> ResolveAsync(string tenantId, IReadOnlyCollection<string> userIds, CancellationToken ct = default);
}
