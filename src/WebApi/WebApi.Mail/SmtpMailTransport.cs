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

    public async Task SendAsync(OutgoingMail mail, CancellationToken ct = default)
    {
        var o = options.CurrentValue;
        if (!o.IsConfigured) throw new InvalidOperationException("Mail is not configured (Mail:Host and Mail:FromAddress).");

        var message = new MimeMessage();
        var fromAddress = mail.FromAddress ?? o.FromAddress!;
        message.From.Add(new MailboxAddress(mail.FromName ?? o.FromName ?? fromAddress, fromAddress));
        if (mail.ReplyTo is { Length: > 0 } replyTo) message.ReplyTo.Add(MailboxAddress.Parse(replyTo));
        message.To.Add(new MailboxAddress(mail.ToName ?? mail.To, mail.To));
        message.Subject = mail.Subject;
        message.Body = new BodyBuilder { HtmlBody = mail.HtmlBody, TextBody = mail.TextBody }.ToMessageBody();

        using var client = new SmtpClient { Timeout = (int)o.Timeout.TotalMilliseconds };
        await client.ConnectAsync(o.Host!, o.Port, Security(o), ct);
        if (!string.IsNullOrEmpty(o.UserName)) await client.AuthenticateAsync(o.UserName, o.Password ?? "", ct);
        await client.SendAsync(message, ct);
        await client.DisconnectAsync(quit: true, ct);
        // The recipient only: never the body, which may hold a one-time link.
        logger.LogInformation("Mail '{Subject}' sent to {To}.", mail.Subject, mail.To);
    }

    private static SecureSocketOptions Security(MailOptions o) => o.Security switch
    {
        MailSecurity.None => SecureSocketOptions.None,
        MailSecurity.StartTls => SecureSocketOptions.StartTls,
        MailSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
        _ => SecureSocketOptions.Auto,
    };
}
