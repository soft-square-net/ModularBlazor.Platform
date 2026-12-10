using System.Globalization;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Mail;

/// <summary>
/// <see cref="ITransactionalMail"/> for modules: lays the text out like every platform mail (<see cref="MailLayout"/>, the
/// tenant's name as brand, right to left for Arabic) and sends it now through <see cref="IMailTransport"/>. It keeps nothing and
/// logs nothing about the message: no address, no subject, no link. Scoped (the tenant is the request's or the tenant scope's).
/// </summary>
public sealed class TransactionalMailSender(IMailTransport transport, ITenantContext tenant) : ITransactionalMail
{
    public async Task SendAsync(TransactionalMail mail, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mail);
        if (string.IsNullOrWhiteSpace(mail.ToAddress) || mail.ToAddress.Length > 254 || mail.ToAddress.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
            || mail.ToAddress.Count(c => c == '@') != 1)
            throw new ArgumentException("The recipient is not an address.", nameof(mail));
        var probe = new MailRequest(["x"], mail.Kind, new Dictionary<string, MailContent> { [mail.Language] = mail.Content }).Problem();
        if (probe is not null) throw new ArgumentException(probe, nameof(mail));
        if (mail.UnsubscribeUrl is { } unsubscribe
            && (!Uri.TryCreate(unsubscribe, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || unsubscribe.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || c is '<' or '>')))
            throw new ArgumentException("The unsubscribe address is not an absolute http(s) URL.", nameof(mail));
        if (!transport.IsConfigured) throw new MailNotConfiguredException();

        var culture = CultureInfo.GetCultureInfo(mail.Language);
        var brand = tenant.Tenant?.Name;
        var body = new MailBody(mail.Content.Subject, mail.Content.Paragraphs, mail.Content.ButtonText, mail.Content.ButtonUrl, mail.Content.Notes, Brand: brand);
        var (html, text) = MailLayout.Render(body, culture);
        await transport.SendAsync(new OutgoingMail(mail.ToAddress, mail.Content.Subject, html, text)
        {
            FromName = brand,
            Kind = mail.Kind,
            UnsubscribeUrl = mail.UnsubscribeUrl,
            Metadata = tenant.Tenant is { } t ? new Dictionary<string, string> { [MailMetadata.Tenant] = t.Id } : null,
        }, ct);
    }
}
