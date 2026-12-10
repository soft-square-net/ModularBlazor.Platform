using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace soft.square.net.WebApi.Mail;

/// <summary>SMTP with MailKit: one connection per message (sends are rare: invitations, password links).</summary>
public sealed class SmtpMailTransport(IOptionsMonitor<MailOptions> options, ILogger<SmtpMailTransport> logger) : IMailTransport
{
    public bool IsConfigured => options.CurrentValue.IsConfigured;

    public string Name => "smtp";

    public async Task<MailSendResult> SendAsync(OutgoingMail mail, CancellationToken ct = default)
    {
        var o = options.CurrentValue;
        if (!o.IsConfigured) throw new InvalidOperationException("Mail is not configured (Mail:Host and Mail:FromAddress).");

        var message = new MimeMessage();
        var fromAddress = mail.FromAddress ?? o.FromAddress!;
        message.From.Add(new MailboxAddress(mail.FromName ?? o.FromName ?? fromAddress, fromAddress));
        if (mail.ReplyTo is { Length: > 0 } replyTo) message.ReplyTo.Add(MailboxAddress.Parse(replyTo));
        message.To.Add(new MailboxAddress(mail.ToName ?? mail.To, mail.To));
        message.Subject = mail.Subject;
        if (mail.Kind is { Length: > 0 } kind) message.Headers.Add("X-Mail-Kind", kind);
        if (mail.UnsubscribeUrl is { Length: > 0 } unsubscribe) message.Headers.Add("List-Unsubscribe", "<" + unsubscribe + ">");
        foreach (var (key, value) in mail.Metadata ?? new Dictionary<string, string>())
            message.Headers.Add("X-Mail-" + char.ToUpperInvariant(key[0]) + key[1..], value);
        message.Body = new BodyBuilder { HtmlBody = mail.HtmlBody, TextBody = mail.TextBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = (int)o.Timeout.TotalMilliseconds };
        await client.ConnectAsync(o.Host!, o.Port, Security(o), ct);
        if (!string.IsNullOrEmpty(o.UserName)) await client.AuthenticateAsync(o.UserName, o.Password ?? "", ct);
        var response = await client.SendAsync(message, ct);
        await client.DisconnectAsync(quit: true, ct);
        // The recipient only: never the body, which may hold a one-time link.
        logger.LogInformation("Mail '{Subject}' sent to {To}.", mail.Subject, mail.To);
        return new MailSendResult(null, response);
    }

    private static SecureSocketOptions Security(MailOptions o) => o.Security switch
    {
        MailSecurity.None => SecureSocketOptions.None,
        MailSecurity.StartTls => SecureSocketOptions.StartTls,
        MailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
        _ => SecureSocketOptions.Auto,
    };
}
