using System.Text.RegularExpressions;
using soft.square.net.WebApi.Contracts.Messaging;

namespace soft.square.net.WebApi.Contracts.Mail;

/// <summary>Permissions of the "mail" core module (tenant grants).</summary>
public static class MailPermissions
{
    /// <summary>Email members of the tenant from the mail page or <c>POST /api/mail/send</c>; never while acting as another member.</summary>
    public const string Send = "mail.send";

    /// <summary>Read the tenant's mail log: who was sent what, when, and what failed (subjects and addresses, never bodies).</summary>
    public const string LogRead = "mail.log.read";

    /// <summary>Change the tenant's mail settings (sender name, reply-to, language, on/off) and send a test message to oneself.</summary>
    public const string SettingsManage = "mail.settings.manage";
}

/// <summary>
/// What one message says in one language, as plain text (the mail module lays it out and encodes it).
/// </summary>
/// <param name="Subject">The subject line, also the message's heading.</param>
/// <param name="Paragraphs">The body, one entry per paragraph.</param>
/// <param name="ButtonText">The label of the one button; with <paramref name="ButtonUrl"/>, or no button.</param>
/// <param name="ButtonUrl">An absolute http(s) URL: a page of the platform, never a one-time secret (bodies are kept until sent).</param>
/// <param name="Notes">Small print under the button.</param>
public sealed record MailContent(string Subject, IReadOnlyList<string> Paragraphs, string? ButtonText = null, string? ButtonUrl = null,
    IReadOnlyList<string>? Notes = null);

/// <summary>
/// A request to email members of the tenant, published as the integration event <see cref="MailEvents.Requested"/> (see
/// <see cref="MailRequestExtensions.RequestMail"/>). The "mail" core module handles it in the same tenant: it looks up
/// each member's address on the identity service (the publisher never needs one), lays the text out with the tenant's
/// name, queues one message per member and sends them from its workers, with retries. Members who are not active
/// members of the tenant, or have no address, are skipped (and logged).
/// </summary>
/// <param name="UserIds">Who: token subjects of members of the tenant (1 to <see cref="MaxRecipients"/>).</param>
/// <param name="Kind">What sort of message, for the log and for members' choices: <c>{module}.{what}</c>, e.g. <c>content.post-assigned</c>.</param>
/// <param name="Content">The text by language (<c>ar</c>, <c>en</c>); the tenant's mail language is used, else Arabic, else any one.</param>
/// <param name="RequestedBy">The user who caused it, when one did (shown in the log).</param>
/// <param name="Essential">
/// Sent even to members who turned mail of this kind (or all optional mail) off: only for what they must get, such as
/// security notices. Ordinary notifications leave it false, so each member can choose (<c>/api/mail/preferences</c>).
/// Addresses on the tenant's suppression list (bounced, complained) get nothing either way.
/// </param>
public sealed partial record MailRequest(IReadOnlyList<string> UserIds, string Kind, IReadOnlyDictionary<string, MailContent> Content,
    string? RequestedBy = null, bool Essential = false)
{
    public const int MaxRecipients = 200;
    public const int MaxSubject = 200;
    public const int MaxParagraphs = 30;
    public const int MaxParagraphLength = 4000;
    public const int MaxKindLength = 64;

    /// <summary>The first thing wrong with the request, in words for developers; null when it is valid.</summary>
    public string? Problem()
    {
        var ids = UserIds?.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).Count() ?? 0;
        if (ids is < 1 or > MaxRecipients) return $"A mail request names 1 to {MaxRecipients} members.";
        if (Kind is not { Length: > 0 and <= MaxKindLength } || !KindPattern().IsMatch(Kind))
            return "The kind is '{module}.{what}': lowercase words of a-z and 0-9, joined by '.' or '-'.";
        if (Content is not { Count: > 0 }) return "A mail request has its text in at least one language.";
        foreach (var (language, content) in Content)
        {
            if (language is not { Length: >= 2 and <= 10 }) return $"'{language}' is not a language tag.";
            if (content is null || string.IsNullOrWhiteSpace(content.Subject) || content.Subject.Length > MaxSubject)
                return $"The subject ({language}) has 1 to {MaxSubject} characters.";
            if (content.Subject.Contains('\r') || content.Subject.Contains('\n')) return $"The subject ({language}) is one line.";
            var paragraphs = content.Paragraphs ?? [];
            if (paragraphs.Count > MaxParagraphs || paragraphs.Concat(content.Notes ?? []).Any(p => p is null || p.Length > MaxParagraphLength))
                return $"At most {MaxParagraphs} paragraphs ({language}) of at most {MaxParagraphLength} characters.";
            if (content.ButtonUrl is not null && (!Uri.TryCreate(content.ButtonUrl, UriKind.Absolute, out var url)
                    || url.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(content.ButtonText)))
                return $"The button ({language}) has a text and an absolute http(s) URL.";
        }
        return null;
    }

    [GeneratedRegex("^[a-z0-9]+(?:[.-][a-z0-9]+)*$")]
    private static partial Regex KindPattern();
}

/// <summary>The integration events of mail.</summary>
public static class MailEvents
{
    /// <summary>A <see cref="MailRequest"/>: published by any module, handled by the "mail" core module.</summary>
    public const string Requested = "mail.requested.v1";
}

public static class MailRequestExtensions
{
    /// <summary>
    /// Asks the "mail" module to email members (<see cref="MailRequest"/>). Like every integration event it is sent once
    /// the module's own changes commit, and never when they roll back: mail about something that did not happen is never
    /// sent. Without the mail module (or a mail server) nothing is sent.
    /// </summary>
    /// <param name="subject">What the mail is about, e.g. "post:42" (the event's subject).</param>
    /// <exception cref="ArgumentException">The request is not valid (<see cref="MailRequest.Problem"/>).</exception>
    public static IntegrationEnvelope RequestMail(this IIntegrationEvents events, MailRequest request, string subject)
    {
        if (request.Problem() is { } problem) throw new ArgumentException(problem, nameof(request));
        return events.Publish(MailEvents.Requested, request, subject);
    }
}
