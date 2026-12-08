using System.Globalization;
using Microsoft.EntityFrameworkCore;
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
/// Each message is laid out with the tenant's look (<see cref="MailTenantSettings"/>) and its wording of the kind
/// (<see cref="MailTemplate"/>); members who turned the kind off (<see cref="MailOptOut"/>, unless the request is
/// essential) and suppressed addresses (<see cref="MailSuppression"/>) are skipped.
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
        var template = await db.Templates.AsNoTracking().FirstOrDefaultAsync(t => t.Kind == request.Kind && t.Language == language, ct);

        var skipAll = !transport.IsConfigured ? MailSkipReasons.NoServer : !settings.Enabled ? MailSkipReasons.Disabled : null;
        var found = skipAll is null
            ? (await addresses.ResolveAsync(current.Id, ids, ct)).ToDictionary(a => a.UserId, StringComparer.Ordinal)
            : [];
        var optedOut = skipAll is not null || request.Essential ? [] : (await db.OptOuts.AsNoTracking()
                .Where(o => ids.Contains(o.UserId) && (o.Kind == request.Kind || o.Kind == MailOptOut.AllKinds))
                .Select(o => o.UserId).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var suppressed = await SuppressedAsync(db, found.Values.Select(a => a.Email), ct);

        var now = time.GetUtcNow();
        var skips = new List<MailSkip>();
        var rendered = new Dictionary<string, (string Subject, string Html, string Text)>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            found.TryGetValue(id, out var address);
            var reason = skipAll
                ?? (address is null ? MailSkipReasons.NoAddress
                    : !address.Active ? MailSkipReasons.Suspended
                    : optedOut.Contains(id) ? MailSkipReasons.OptedOut
                    : suppressed.Contains(address.Email.ToLowerInvariant()) ? MailSkipReasons.Suppressed
                    : null);
            if (reason is not null) skips.Add(new MailSkip(id, reason));

            // The text depends on the member only through {name}: laid out once per name.
            var name = template is not null && Uses(template, "{name}") ? address?.DisplayName ?? "" : "";
            if (!rendered.TryGetValue(name, out var message))
                rendered[name] = message = Render(content, template, settings, brand, name, language);

            db.Messages.Add(new MailMessage
            {
                Id = Guid.CreateVersion7(),
                TenantId = current.Id,
                Kind = request.Kind,
                Source = Cut(source, MailMessage.MaxSource),
                UserId = Cut(id, MailMessage.MaxUserId),
                ToAddress = address?.Email is { } email ? Cut(email, MailMessage.MaxAddress) : null,
                ToName = address?.DisplayName is { } display ? Cut(display, MailMessage.MaxName) : null,
                Subject = Cut(message.Subject, MailMessage.MaxSubject),
                Language = language,
                HtmlBody = reason is null ? message.Html : null,
                TextBody = reason is null ? message.Text : null,
                Status = reason is null ? MailStatus.Queued : MailStatus.Skipped,
                CreatedAt = now,
                NextAttemptAt = now,
                LastError = reason,
                RequestedBy = request.RequestedBy is { } by ? Cut(by, MailMessage.MaxUserId) : null,
                Essential = request.Essential,
                Stamp = Guid.NewGuid(),
            });
        }
        return new MailQueued(ids.Count - skips.Count, skips.Count, skips);
    }

    /// <summary>The message as the tenant words and dresses it: the template's subject and intro, the brand, accent and footer.</summary>
    public static (string Subject, string Html, string Text) Render(MailContent content, MailTemplate? template, MailTenantSettings settings,
        string brand, string name, string language)
    {
        var original = content.Subject.Trim();
        string Fill(string text) => text.Replace("{subject}", original).Replace("{name}", name).Replace("{tenant}", brand).Trim();
        var subject = template?.Subject is { Length: > 0 } s ? Fill(s) : original;
        if (subject.Length == 0) subject = original;
        var paragraphs = content.Paragraphs ?? [];
        if (template?.Intro is { Length: > 0 } intro && Fill(intro) is { Length: > 0 } filled) paragraphs = [filled, .. paragraphs];
        var (html, text) = MailLayout.Render(new MailBody(subject, paragraphs, content.ButtonText, content.ButtonUrl, content.Notes, brand,
            settings.AccentColor, settings.Footer), Culture(language));
        return (subject, html, text);
    }

    /// <summary>The lower-cased addresses among <paramref name="emails"/> that are on the tenant's suppression list.</summary>
    public static async Task<HashSet<string>> SuppressedAsync(MailDb db, IEnumerable<string?> emails, CancellationToken ct)
    {
        var wanted = emails.Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e!.Trim().ToLowerInvariant()).Distinct().ToList();
        if (wanted.Count == 0) return [];
        return (await db.Suppressions.AsNoTracking().Where(s => wanted.Contains(s.Address)).Select(s => s.Address).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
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

    private static bool Uses(MailTemplate t, string placeholder) =>
        (t.Subject?.Contains(placeholder, StringComparison.Ordinal) ?? false) || (t.Intro?.Contains(placeholder, StringComparison.Ordinal) ?? false);

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
