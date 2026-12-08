namespace soft.square.net.WebApi.Mail;

/// <summary>One message: one recipient, a subject, and an HTML body with its plain-text alternative.</summary>
public sealed record OutgoingMail(string To, string Subject, string HtmlBody, string TextBody, string? ToName = null)
{
    /// <summary>The sender's name; null: <see cref="MailOptions.FromName"/>.</summary>
    public string? FromName { get; init; }

    /// <summary>
    /// The sender's address; null: <see cref="MailOptions.FromAddress"/>. The caller checks it is one the deployment may
    /// send from (<see cref="MailOptions.AllowedFromDomains"/>), or receivers' servers will mark the message as forged.
    /// </summary>
    public string? FromAddress { get; init; }

    /// <summary>Where replies go; null: to the sender.</summary>
    public string? ReplyTo { get; init; }
}

/// <summary>Sends one message now. Callers that must not lose mail queue it first and send from a worker.</summary>
public interface IMailTransport
{
    /// <summary>Whether a server and a sender are configured; when false, <see cref="SendAsync"/> throws.</summary>
    bool IsConfigured { get; }

    Task SendAsync(OutgoingMail mail, CancellationToken ct = default);
}
