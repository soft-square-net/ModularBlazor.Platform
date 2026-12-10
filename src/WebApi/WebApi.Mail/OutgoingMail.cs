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

    /// <summary>An absolute http(s) address sent as the <c>List-Unsubscribe</c> header (a link the mail client shows); null: none.</summary>
    public string? UnsubscribeUrl { get; init; }

    /// <summary>What sort of message (<c>{module}.{what}</c>): a relay's tag, an SMTP header.</summary>
    public string? Kind { get; init; }

    /// <summary>
    /// Short values a relay keeps with the message and sends back with its delivery events (Postmark's metadata), and SMTP
    /// sends as <c>X-Mail-*</c> headers: the mail module puts the tenant and its message id here
    /// (<see cref="MailMetadata"/>). Never personal data.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}

/// <summary>The keys of <see cref="OutgoingMail.Metadata"/> the platform uses.</summary>
public static class MailMetadata
{
    public const string Tenant = "tenant";
    public const string Message = "message";
}

/// <summary>What the server said when it took a message.</summary>
/// <param name="ProviderMessageId">The relay's id of the message (its delivery events name it); null over SMTP.</param>
/// <param name="Response">The server's answer, e.g. "250 2.0.0 Ok: queued as 4F1A2".</param>
public sealed record MailSendResult(string? ProviderMessageId, string? Response);

/// <summary>Sends one message now. Callers that must not lose mail queue it first and send from a worker.</summary>
public interface IMailTransport
{
    /// <summary>Whether a server and a sender are configured; when false, <see cref="SendAsync"/> throws.</summary>
    bool IsConfigured { get; }

    /// <summary>Which transport: <c>smtp</c> or <c>postmark</c>.</summary>
    string Name => "smtp";

    /// <summary>Whether the server reports deliveries, bounces and complaints later (a relay's webhooks).</summary>
    bool ReportsDelivery => false;

    Task<MailSendResult> SendAsync(OutgoingMail mail, CancellationToken ct = default);
}
