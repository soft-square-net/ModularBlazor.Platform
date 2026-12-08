using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Identity.Server.Admin;
using soft.square.net.WebApi.Identity.Server.Data;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Identity.Server.Mail;

/// <summary>
/// The emails of the identity service, written to its outbox (<see cref="MailOutboxMessage"/>) and sent by
/// <see cref="MailOutboxSender"/>. In the language of the request (Arabic by default). Without a configured mail
/// server (<see cref="MailOptions.IsConfigured"/>) nothing is queued and each method answers false: the admin then
/// passes the link on, as before.
/// </summary>
public sealed class IdentityMail(IdentityDb db, UserManager<ApplicationUser> users, IOptionsMonitor<MailOptions> mail,
    IOptions<IdentityServerOptions> options, IServiceProvider services, TimeProvider time)
{
    // Resolved on first use: a host without the sign-in pages' localization (and without mail) still builds.
    private IStringLocalizer<Program>? _texts;
    private IStringLocalizer<Program> texts => _texts ??= services.GetRequiredService<IStringLocalizer<Program>>();

    public const string InvitationsPath = "Account/Invitations";

    public bool IsEnabled => mail.CurrentValue.IsConfigured;

    /// <summary>An invitation: a new account's set-password link, or a note to an existing account to sign in and accept.</summary>
    public async Task<bool> InvitedAsync(string tenant, MemberInvited invited, HttpRequest request, CancellationToken ct)
    {
        if (!IsEnabled) return false;
        var user = await users.FindByIdAsync(invited.UserId);
        if (user?.Email is null) return false;
        var tenantName = await TenantNameAsync(tenant, ct);
        if (invited.SetPasswordLink is { } link) return await SetPasswordAsync(user, link, tenantName, ct);

        var url = SetPasswordLinks.PublicBaseUrl(options.Value, request) + InvitationsPath;
        var (html, text) = MailLayout.Render(
            texts["You are invited to {0}", tenantName],
            [Greeting(user), texts["You have been invited to join {0}. Sign in to accept the invitation.", tenantName]],
            texts["View my invitations"], url,
            [texts["If you did not expect this email, you can ignore it."]], CultureInfo.CurrentUICulture);
        return await QueueAsync(MailKinds.Invitation, user, texts["You are invited to {0}", tenantName], html, text, ct);
    }

    /// <summary>A set-password link for an account without a password (a new invitation, or a fresh link from an admin).</summary>
    public async Task<bool> SetPasswordAsync(string userId, SetPasswordLink link, string? tenant, CancellationToken ct)
    {
        if (!IsEnabled) return false;
        var user = await users.FindByIdAsync(userId);
        if (user?.Email is null) return false;
        return await SetPasswordAsync(user, link, tenant is null ? null : await TenantNameAsync(tenant, ct), ct);
    }

    /// <summary>A forgot-password link the user asked for on the sign-in page.</summary>
    public async Task<bool> ResetPasswordAsync(ApplicationUser user, string url, TimeSpan lifetime, CancellationToken ct)
    {
        if (!IsEnabled || user.Email is null) return false;
        var (html, text) = MailLayout.Render(
            texts["Reset your password"],
            [Greeting(user), texts["We received a request to reset the password of your account. Choose a new password with the button below."]],
            texts["Choose a new password"], url,
            [Lifetime(lifetime), texts["If you did not ask for this, ignore this email: your password stays as it is."]],
            CultureInfo.CurrentUICulture);
        return await QueueAsync(MailKinds.ResetPassword, user, texts["Reset your password"], html, text, ct);
    }

    /// <summary>Whether a message of this kind went to this address after <paramref name="since"/> (a guard against repeated requests).</summary>
    public async Task<bool> SentRecentlyAsync(string to, string kind, DateTimeOffset since, CancellationToken ct) =>
        // The few rows of one address, compared in memory (SQLite in tests does not compare DateTimeOffset values).
        (await db.MailOutbox.Where(m => m.To == to && m.Kind == kind).Select(m => m.CreatedAt).ToListAsync(ct)).Any(c => c >= since);

    private async Task<bool> SetPasswordAsync(ApplicationUser user, SetPasswordLink link, string? tenantName, CancellationToken ct)
    {
        var subject = tenantName is null ? texts["Set your password"] : texts["You are invited to {0}", tenantName];
        var invitation = tenantName is null
            ? texts["Choose a password for your account to start using it."]
            : texts["You have been invited to join {0}. Choose a password to activate your account.", tenantName];
        var (html, text) = MailLayout.Render(subject, [Greeting(user), invitation], texts["Set my password"], link.Url,
            [Lifetime(link.ExpiresAt - time.GetUtcNow()), texts["If you did not expect this email, you can ignore it."]],
            CultureInfo.CurrentUICulture);
        return await QueueAsync(MailKinds.SetPassword, user, subject, html, text, ct);
    }

    private async Task<bool> QueueAsync(string kind, ApplicationUser user, string subject, string html, string text, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        db.MailOutbox.Add(new MailOutboxMessage
        {
            Kind = kind, UserId = user.Id, To = user.Email!, ToName = user.DisplayName, Subject = subject,
            HtmlBody = html, TextBody = text, CreatedAt = now, NextAttemptAt = now,
        });
        await db.SaveChangesAsync(ct);
        return true;
    }

    private string Greeting(ApplicationUser user) =>
        string.IsNullOrWhiteSpace(user.DisplayName) ? texts["Hello,"] : texts["Hello {0},", user.DisplayName];

    /// <summary>"Works once, for N days/hours" (a duration, not a date: no time zone or calendar to get wrong).</summary>
    private string Lifetime(TimeSpan lifetime) => lifetime.TotalHours >= 48
        ? texts["This link works once, for {0} days.", (int)Math.Round(lifetime.TotalDays)]
        : texts["This link works once, for {0} hours.", Math.Max(1, (int)Math.Round(lifetime.TotalHours))];

    private async Task<string> TenantNameAsync(string tenant, CancellationToken ct) =>
        await db.Tenants.Where(t => t.TenantId == tenant).Select(t => t.DisplayName).FirstOrDefaultAsync(ct) is { Length: > 0 } name ? name : tenant;
}
