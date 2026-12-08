using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Modules.Core.Mail;

/// <summary>What a request became: messages queued for sending, and recipients skipped (logged with the reason).</summary>
public sealed record MailQueued(int Queued, int Skipped, IReadOnlyList<MailSkip> Skips);

public sealed record MailSkip(string UserId, string Reason);

/// <summary>
/// Turns a <see cref="MailRequest"/> into one message per member in the current tenant's queue (scoped). It adds rows to
/// <see cref="MailDb"/> and leaves saving to the caller: the event handler's transaction, or the endpoint.
/// </summary>
public sealed class MailQueue(MailDb db, IMemberAddresses addresses, IMailTransport transport, ITenantContext tenant, TimeProvider time)
{
    public async Task<MailQueued> EnqueueAsync(MailRequest request, string source, CancellationToken ct)
    {
        if (request.Problem() is { } problem) throw new ArgumentException(problem, nameof(request));
        var current = tenant.Required;
        var settings = await SettingsAsync(ct);
        var ids = request.UserIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal).ToList();
        var language = Language(request.Content.Keys, settings.Language);
        var content = request.Content[language];
        var brand = string.IsNullOrWhiteSpace(settings.FromName) ? current.Name : settings.FromName;
        var (html, text) = MailLayout.Render(new MailBody(content.Subject.Trim(), content.Paragraphs ?? [], content.ButtonText, content.ButtonUrl,
            content.Notes, brand), Culture(language));

        var skipAll = !transport.IsConfigured ? MailSkipReasons.NoServer : !settings.Enabled ? MailSkipReasons.Disabled : null;
        var found = skipAll is null
            ? (await addresses.ResolveAsync(current.Id, ids, ct)).ToDictionary(a => a.UserId, StringComparer.Ordinal)
            : [];

        var now = time.GetUtcNow();
        var skips = new List<MailSkip>();
        foreach (var id in ids)
        {
            found.TryGetValue(id, out var address);
            var reason = skipAll ?? (address is null ? MailSkipReasons.NoAddress : !address.Active ? MailSkipReasons.Suspended : null);
            if (reason is not null) skips.Add(new MailSkip(id, reason));
            db.Messages.Add(new MailMessage
            {
                Id = Guid.CreateVersion7(),
                TenantId = current.Id,
                Kind = request.Kind,
                Source = Cut(source, MailMessage.MaxSource),
                UserId = Cut(id, MailMessage.MaxUserId),
                ToAddress = address?.Email is { } email ? Cut(email, MailMessage.MaxAddress) : null,
                ToName = address?.DisplayName is { } name ? Cut(name, MailMessage.MaxName) : null,
                Subject = Cut(content.Subject.Trim(), MailMessage.MaxSubject),
                Language = language,
                HtmlBody = reason is null ? html : null,
                TextBody = reason is null ? text : null,
                Status = reason is null ? MailStatus.Queued : MailStatus.Skipped,
                CreatedAt = now,
                NextAttemptAt = now,
                LastError = reason,
                RequestedBy = request.RequestedBy is { } by ? Cut(by, MailMessage.MaxUserId) : null,
                Stamp = Guid.NewGuid(),
            });
        }
        return new MailQueued(ids.Count - skips.Count, skips.Count, skips);
    }

    /// <summary>The tenant's settings, or the defaults when it never saved any.</summary>
    public async Task<MailTenantSettings> SettingsAsync(CancellationToken ct) =>
        await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new MailTenantSettings { TenantId = tenant.Required.Id };

    /// <summary>The tenant's language if the request has it, else Arabic, else English, else the first one.</summary>
    public static string Language(IEnumerable<string> available, string preferred)
    {
        var languages = available.ToList();
        foreach (var wanted in new[] { preferred, "ar", "en" })
            if (languages.FirstOrDefault(l => string.Equals(l, wanted, StringComparison.OrdinalIgnoreCase)) is { } match) return match;
        return languages[0];
    }

    public static CultureInfo Culture(string language)
    {
        try { return CultureInfo.GetCultureInfo(language); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
