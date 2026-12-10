namespace soft.square.net.WebApi.Contracts.Mail;

/// <summary>
/// One message to one address that is not (necessarily) a member of the tenant: a newsletter's confirmation, a reader's
/// unsubscribe confirmation. For members, ask the "mail" module instead (<see cref="MailRequest"/>: by user id, queued, with
/// the members' choices and the suppression list).
/// </summary>
/// <param name="ToAddress">The recipient's address. Never logged by the host.</param>
/// <param name="Kind">What sort of message, <c>{module}.{what}</c> (see <see cref="MailRequest.Kind"/>).</param>
/// <param name="Language"><c>ar</c> or <c>en</c> (or another tag): the direction and the layout's language.</param>
/// <param name="Content">The text. Unlike a queued <see cref="MailRequest"/>, the button's URL may carry a one-time secret: the
/// message is sent at once and nothing of it is kept.</param>
/// <param name="UnsubscribeUrl">Optional: an absolute http(s) address a mail client may offer as "Unsubscribe" (the
/// <c>List-Unsubscribe</c> header; no one-click POST). Null: no header.</param>
public sealed record TransactionalMail(string ToAddress, string Kind, string Language, MailContent Content, string? UnsubscribeUrl = null);

/// <summary>
/// Sends one <see cref="TransactionalMail"/> now, from the deployment's sender under the tenant's name, through the host's
/// mail server (<c>Mail</c> settings). **Nothing is queued, logged or kept** (no address, no body), so a failure is the
/// caller's to handle: it throws <see cref="MailNotConfiguredException"/> when the deployment has no mail server, and any
/// other exception when the server refused or could not be reached. Registered by the host; absent in a test host.
/// </summary>
public interface ITransactionalMail
{
    /// <exception cref="ArgumentException">The message is not valid (no address, or <see cref="MailRequest"/>'s content rules broken).</exception>
    /// <exception cref="MailNotConfiguredException">The deployment has no mail server or sender.</exception>
    Task SendAsync(TransactionalMail mail, CancellationToken ct = default);
}

/// <summary>The deployment has no mail server or from-address (<c>Mail</c> settings): nothing can be sent.</summary>
public sealed class MailNotConfiguredException() : InvalidOperationException("The deployment has no mail server configured.");
