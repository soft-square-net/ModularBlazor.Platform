using System.Net.Mail;
using System.Text.RegularExpressions;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Modules.Core.Mail;

/// <param name="Configured">The deployment has a mail server and a sender.</param>
/// <param name="AddressesAvailable">The host can look up members' addresses (its members client is configured).</param>
/// <param name="FromAddress">The deployment's sender address.</param>
/// <param name="AllowedFromDomains">Domains the tenant may choose its own sender address in.</param>
/// <param name="Transport">How mail leaves: <c>smtp</c> or <c>postmark</c>.</param>
/// <param name="ReportsDelivery">The relay reports deliveries, bounces and complaints, and its webhook is set up.</param>
public sealed record MailServerStatus(bool Configured, bool AddressesAvailable, string? FromAddress, string? FromName, IReadOnlyList<string> AllowedFromDomains,
    string Transport = "smtp", bool ReportsDelivery = false);

/// <param name="FromName">null: the tenant's name.</param>
/// <param name="FromAddress">null: the deployment's address.</param>
/// <param name="AccentColor">The colour of the brand line and the button, <c>#rrggbb</c>; null: the platform's.</param>
/// <param name="Footer">Plain text at the foot of every message; null: none.</param>
public sealed record MailSettingsDto(bool Enabled, string? FromName, string? FromAddress, string? ReplyTo, string Language,
    DateTimeOffset? UpdatedAt = null, string? UpdatedBy = null, string? AccentColor = null, string? Footer = null);

/// <summary>The body of <c>POST /api/mail/send</c>: plain text; paragraphs are separated by an empty line.</summary>
public sealed record SendMailInput(IReadOnlyList<string> UserIds, string Subject, string Body, string? ButtonText = null, string? ButtonUrl = null);

/// <summary>One message in the log: never its body.</summary>
public sealed record MailLogItem(Guid Id, string Kind, string Source, string UserId, string? ToAddress, string? ToName, string Subject,
    string Status, string? Error, int Attempts, DateTimeOffset CreatedAt, DateTimeOffset? SentAt, DateTimeOffset? NextAttemptAt, string? RequestedBy,
    bool Essential = false, string? ServerResponse = null, DateTimeOffset? ReportedAt = null);

public sealed record MailLogPage(IReadOnlyList<MailLogItem> Items, int Total, IReadOnlyDictionary<string, int> Counts);

/// <summary>/api/mail: the tenant's mail, each route under its permission (<see cref="MailPermissions"/>).</summary>
public sealed partial class MailEndpoints : ICarterModule
{
    public const string ManualKind = "mail.message";
    public const string TestKind = "mail.test";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("status", (IMailTransport transport, IMemberAddresses addresses, IOptionsMonitor<MailOptions> options) =>
            {
                var o = options.CurrentValue;
                return new MailServerStatus(transport.IsConfigured, addresses.IsAvailable, o.FromAddress, o.FromName, o.AllowedFromDomains,
                    transport.Name, transport.ReportsDelivery && !string.IsNullOrEmpty(o.WebhookSecret));
            })
            .RequirePermission(MailPermissions.SettingsManage, MailPermissions.LogRead, MailPermissions.Send)
            .WithName("Mail_Status")
            .WithSummary("Whether the deployment can send mail, and its sender.");

        app.MapGet("settings", async (MailQueue queue, CancellationToken ct) => ToDto(await queue.SettingsAsync(ct)))
            .RequirePermission(MailPermissions.SettingsManage)
            .WithName("Mail_GetSettings")
            .WithSummary("The tenant's mail settings.");

        app.MapPut("settings", async (MailSettingsDto input, MailDb db, ITenantContext tenant, IAccessScopes access, IOptionsMonitor<MailOptions> options,
                TimeProvider time, CancellationToken ct) =>
            {
                if (Check(input, options.CurrentValue) is { } problem)
                    return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest, title: "Bad mail settings");
                var row = await db.Settings.FirstOrDefaultAsync(ct);
                if (row is null) db.Settings.Add(row = new MailTenantSettings { TenantId = tenant.Required.Id });
                row.Enabled = input.Enabled;
                row.FromName = Clean(input.FromName);
                row.FromAddress = Clean(input.FromAddress);
                row.ReplyTo = Clean(input.ReplyTo);
                row.Language = input.Language.Trim();
                row.AccentColor = Clean(input.AccentColor)?.ToLowerInvariant();
                row.Footer = Clean(input.Footer);
                row.UpdatedAt = time.GetUtcNow();
                row.UpdatedBy = access.UserId;
                await db.SaveChangesAsync(ct);
                return Results.Ok(ToDto(row));
            })
            .RequirePermission(MailPermissions.SettingsManage)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("Mail_SetSettings")
            .WithSummary("Changes the tenant's mail settings.");

        app.MapPost("test", async (MailQueue queue, MailDb db, IAccessScopes access, CancellationToken ct) =>
            {
                if (access.UserId is not { } me) return Results.Unauthorized();
                var request = new MailRequest([me], TestKind, new Dictionary<string, MailContent>
                {
                    ["ar"] = new("رسالة تجريبية", ["هذه رسالة تجريبية من إعدادات البريد. إذا وصلتك، فإن إرسال البريد يعمل."]),
                    ["en"] = new("Test message", ["This is a test message from the mail settings. If it reached you, sending mail works."]),
                }, me, Essential: true);
                return await QueueAsync(queue, db, request, ct);
            })
            .RequirePermission(MailPermissions.SettingsManage)
            .Produces<MailQueued>()
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithName("Mail_Test")
            .WithSummary("Queues a test message to the caller.");

        app.MapPost("send", async (SendMailInput input, MailQueue queue, MailDb db, IAccessScopes access, CancellationToken ct) =>
            {
                var settings = await queue.SettingsAsync(ct);
                var paragraphs = Paragraphs().Split(input.Body ?? "").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
                if (paragraphs.Count == 0)
                    return Results.Problem("The message has no text.", statusCode: StatusCodes.Status400BadRequest, title: "Bad message");
                var request = new MailRequest(input.UserIds ?? [], ManualKind, new Dictionary<string, MailContent>
                {
                    [settings.Language] = new((input.Subject ?? "").Trim(), paragraphs,
                        string.IsNullOrWhiteSpace(input.ButtonText) ? null : input.ButtonText.Trim(),
                        string.IsNullOrWhiteSpace(input.ButtonUrl) ? null : input.ButtonUrl.Trim()),
                }, access.UserId);
                if (request.Problem() is { } problem)
                    return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest, title: "Bad message");
                return await QueueAsync(queue, db, request, ct);
            })
            .RequirePermission(MailPermissions.Send)
            .Produces<MailQueued>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .WithName("Mail_Send")
            .WithSummary("Emails members of the tenant (plain text; an empty line starts a paragraph).");

        app.MapGet("messages", async (string? status, string? q, int? skip, int? take, MailDb db, CancellationToken ct) =>
            {
                var size = Math.Clamp(take ?? 50, 1, 200);
                var from = Math.Max(0, skip ?? 0);
                var all = db.Messages.AsNoTracking();
                var counts = (await all.GroupBy(m => m.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
                    .ToDictionary(c => c.Key.ToString(), c => c.Count);
                var query = all;
                if (Enum.TryParse<MailStatus>(status, ignoreCase: true, out var wanted)) query = query.Where(m => m.Status == wanted);
                if (q?.Trim() is { Length: > 0 } text)
                {
                    var needle = text.ToLower();
                    query = query.Where(m => m.Subject.ToLower().Contains(needle) || (m.ToAddress ?? "").ToLower().Contains(needle)
                        || (m.ToName ?? "").ToLower().Contains(needle) || m.Kind.Contains(needle));
                }
                var total = await query.CountAsync(ct);
                List<MailMessage> rows = db.IsSqlite
                    ? (await query.ToListAsync(ct)).OrderByDescending(m => m.CreatedAt).Skip(from).Take(size).ToList()
                    : await query.OrderByDescending(m => m.CreatedAt).Skip(from).Take(size).ToListAsync(ct);
                return new MailLogPage(rows.Select(ToItem).ToList(), total, counts);
            })
            .RequirePermission(MailPermissions.LogRead)
            .WithName("Mail_Log")
            .WithSummary("The tenant's mail log, newest first (status: Queued, Sent, Delivered, Bounced, Complained, Failed, Skipped; q: subject, address, name or kind).");
    }

    private static async Task<IResult> QueueAsync(MailQueue queue, MailDb db, MailRequest request, CancellationToken ct)
    {
        try
        {
            var queued = await queue.EnqueueAsync(request, MailModule.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(queued);
        }
        catch (UserNamesUnavailableException e)
        {
            return Results.Problem($"Members' addresses can't be looked up now: {e.Message}", statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Addresses unavailable");
        }
    }

    public static string? Check(MailSettingsDto input, MailOptions options)
    {
        if (input.FromName?.Trim() is { Length: > MailTenantSettings.MaxFromName })
            return $"The sender's name has at most {MailTenantSettings.MaxFromName} characters.";
        if (input.FromName is { } name && (name.Contains('\r') || name.Contains('\n') || name.Contains('"')))
            return "The sender's name is one line, without quotes.";
        if (Clean(input.FromAddress) is { } from && (!IsAddress(from) || !options.MaySendFrom(from)))
            return options.AllowedFromDomains.Count == 0
                ? "This deployment sends from its own address only; leave the sender's address empty."
                : $"The sender's address must be in one of: {string.Join(", ", options.AllowedFromDomains)}.";
        if (Clean(input.ReplyTo) is { } replyTo && !IsAddress(replyTo)) return "The reply-to address is not an email address.";
        if (input.Language is null || !LanguagePattern().IsMatch(input.Language.Trim())) return "The language is a tag such as 'ar' or 'en'.";
        if (Clean(input.AccentColor) is { } color && !MailLayout.IsColor(color)) return "The accent colour is #rrggbb, e.g. #594ae2.";
        if (Clean(input.Footer) is { Length: > MailTenantSettings.MaxFooter }) return $"The footer has at most {MailTenantSettings.MaxFooter} characters.";
        return null;
    }

    private static bool IsAddress(string value) =>
        value.Length <= MailMessage.MaxAddress && MailAddress.TryCreate(value, out var address) && address.Address == value;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static MailSettingsDto ToDto(MailTenantSettings s) => new(s.Enabled, s.FromName, s.FromAddress, s.ReplyTo, s.Language,
        s.UpdatedAt == default ? null : s.UpdatedAt, s.UpdatedBy, s.AccentColor, s.Footer);

    private static MailLogItem ToItem(MailMessage m) => new(m.Id, m.Kind, m.Source, m.UserId, m.ToAddress, m.ToName, m.Subject,
        m.Status.ToString(), m.LastError, m.Attempts, m.CreatedAt, m.SentAt, m.Status == MailStatus.Queued ? m.NextAttemptAt : null, m.RequestedBy,
        m.Essential, m.ServerResponse, m.ReportedAt);

    [GeneratedRegex(@"\r?\n\s*\r?\n")]
    private static partial Regex Paragraphs();

    [GeneratedRegex("^[a-z]{2,3}(-[A-Za-z0-9]{2,8})?$")]
    private static partial Regex LanguagePattern();
}
