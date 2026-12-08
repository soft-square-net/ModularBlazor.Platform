using System.Text.RegularExpressions;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.Core.Mail;

public sealed record MailTemplateDto(string Kind, string Language, string? Subject, string? Intro, DateTimeOffset? UpdatedAt = null, string? UpdatedBy = null);

/// <param name="Templates">The tenant's wordings.</param>
/// <param name="Kinds">The kinds of message the tenant sent so far (what can be worded).</param>
public sealed record MailTemplateList(IReadOnlyList<MailTemplateDto> Templates, IReadOnlyList<string> Kinds);

public sealed record MailPreview(string Subject, string Html);

/// <summary>
/// /api/mail/templates: the tenant's wording of each kind of message, per language (<see cref="MailTemplate"/>), under
/// <see cref="MailPermissions.SettingsManage"/>.
/// </summary>
public sealed partial class MailTemplateEndpoints : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("templates", async (MailDb db, CancellationToken ct) =>
            {
                var templates = await db.Templates.AsNoTracking().ToListAsync(ct);
                var kinds = await db.Messages.AsNoTracking().Select(m => m.Kind).Distinct().ToListAsync(ct);
                return new MailTemplateList(
                    templates.OrderBy(t => t.Kind, StringComparer.Ordinal).ThenBy(t => t.Language, StringComparer.Ordinal).Select(ToDto).ToList(),
                    kinds.Concat(MailPreferences.KnownKinds).Concat(templates.Select(t => t.Kind)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList());
            })
            .RequirePermission(MailPermissions.SettingsManage)
            .WithName("Mail_Templates")
            .WithSummary("The tenant's wordings of its kinds of message, and the kinds it sent.");

        app.MapPut("templates", async (MailTemplateDto input, MailDb db, ITenantContext tenant, IAccessScopes access, TimeProvider time, CancellationToken ct) =>
            {
                if (Check(input) is { } problem) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest, title: "Bad template");
                var kind = input.Kind.Trim();
                var language = input.Language.Trim();
                var row = await db.Templates.FirstOrDefaultAsync(t => t.Kind == kind && t.Language == language, ct);
                var subject = Clean(input.Subject);
                var intro = Clean(input.Intro);
                if (subject is null && intro is null)
                {
                    // Nothing left to say: the module's own wording again.
                    if (row is not null) { db.Templates.Remove(row); await db.SaveChangesAsync(ct); }
                    return Results.NoContent();
                }
                if (row is null) db.Templates.Add(row = new MailTemplate { TenantId = tenant.Required.Id, Kind = kind, Language = language });
                row.Subject = subject;
                row.Intro = intro;
                row.UpdatedAt = time.GetUtcNow();
                row.UpdatedBy = access.UserId;
                await db.SaveChangesAsync(ct);
                return Results.Ok(ToDto(row));
            })
            .RequirePermission(MailPermissions.SettingsManage)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("Mail_SetTemplate")
            .WithSummary("Sets the tenant's wording of a kind of message in a language: a subject and an intro, with {subject}, {name} and {tenant}. Both empty: removed.");

        app.MapDelete("templates/{kind}/{language}", async (string kind, string language, MailDb db, CancellationToken ct) =>
                await db.Templates.Where(t => t.Kind == kind && t.Language == language).ExecuteDeleteAsync(ct) > 0 ? Results.NoContent() : Results.NotFound())
            .RequirePermission(MailPermissions.SettingsManage)
            .WithName("Mail_RemoveTemplate")
            .WithSummary("Goes back to the module's own wording of a kind of message.");

        app.MapPost("templates/preview", async (MailTemplateDto input, MailQueue queue, ITenantContext tenant, CancellationToken ct) =>
            {
                if (Check(input) is { } problem) return Results.Problem(problem, statusCode: StatusCodes.Status400BadRequest, title: "Bad template");
                var settings = await queue.SettingsAsync(ct);
                var brand = string.IsNullOrWhiteSpace(settings.FromName) ? tenant.Required.Name : settings.FromName;
                var arabic = input.Language.Trim().StartsWith("ar", StringComparison.OrdinalIgnoreCase);
                var sample = arabic
                    ? new MailContent("موضوع الرسالة", ["هنا نص الرسالة كما تكتبه الوحدة التي تطلبها."], "فتح", "https://example.com")
                    : new MailContent("The message's subject", ["Here is the text of the message, as the module that asks for it writes it."], "Open", "https://example.com");
                var template = new MailTemplate { Kind = input.Kind.Trim(), Language = input.Language.Trim(), Subject = Clean(input.Subject), Intro = Clean(input.Intro) };
                var (subject, html, _) = MailQueue.Render(sample, template, settings, brand, arabic ? "منى" : "Mona", template.Language);
                return Results.Ok(new MailPreview(subject, html));
            })
            .RequirePermission(MailPermissions.SettingsManage)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("Mail_PreviewTemplate")
            .WithSummary("Lays out a sample message with a wording and the tenant's look, without saving anything.");
    }

    public static string? Check(MailTemplateDto input)
    {
        var kind = input.Kind?.Trim() ?? "";
        if (kind.Length is 0 or > MailMessage.MaxKind || !KindPattern().IsMatch(kind)) return "The kind is '{module}.{what}', e.g. content.post-assigned.";
        if (input.Language is null || !LanguagePattern().IsMatch(input.Language.Trim())) return "The language is a tag such as 'ar' or 'en'.";
        if (Clean(input.Subject) is { } subject && (subject.Length > MailMessage.MaxSubject || subject.Contains('\r') || subject.Contains('\n')))
            return $"The subject is one line of at most {MailMessage.MaxSubject} characters.";
        if (Clean(input.Intro) is { Length: > MailTemplate.MaxIntro }) return $"The intro has at most {MailTemplate.MaxIntro} characters.";
        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static MailTemplateDto ToDto(MailTemplate t) => new(t.Kind, t.Language, t.Subject, t.Intro, t.UpdatedAt == default ? null : t.UpdatedAt, t.UpdatedBy);

    [GeneratedRegex("^[a-z0-9]+(?:[.-][a-z0-9]+)*$")]
    private static partial Regex KindPattern();

    [GeneratedRegex("^[a-z]{2,3}(-[A-Za-z0-9]{2,8})?$")]
    private static partial Regex LanguagePattern();
}
