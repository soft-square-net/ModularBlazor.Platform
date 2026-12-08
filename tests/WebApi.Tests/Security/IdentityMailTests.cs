extern alias identity;

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using identity::soft.square.net.WebApi.Identity.Server.Data;
using identity::soft.square.net.WebApi.Identity.Server.Mail;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The identity service's emails, with a mail server configured: invitations and fresh set-password links are emailed
/// (EmailQueued), "Forgot your password?" emails a reset link, and the outbox sender sends each message once and clears
/// its body. Every <see cref="SetPasswordLinkTests"/> test runs here as well, with mail on.
/// </summary>
public sealed class IdentityMailTests : SetPasswordLinkTests
{
    private readonly FakeTransport _transport = new();

    protected override void ConfigureHost(WebApplicationBuilder builder)
    {
        builder.Configuration["Mail:Host"] = "smtp.test";
        builder.Configuration["Mail:FromAddress"] = "no-reply@test";
        builder.Services.AddPlatformMail(builder.Configuration);
        builder.Services.AddSingleton<IMailTransport>(_transport);
        builder.Services.AddScoped<IdentityMail>();
        // Not as a hosted service: the tests send the outbox themselves.
        builder.Services.AddSingleton<MailOutboxSender>();
    }

    private async Task<IReadOnlyList<OutgoingMail>> SendOutboxAsync()
    {
        var before = _transport.Sent.Count;
        await _app.Services.GetRequiredService<MailOutboxSender>().SendDueAsync(Ct);
        return _transport.Sent.Skip(before).ToList();
    }

    private async Task<List<MailOutboxMessage>> OutboxAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IdentityDb>().MailOutbox.AsNoTracking().ToListAsync(Ct);
    }

    private static string LinkIn(OutgoingMail mail) =>
        WebUtility.HtmlDecode(Regex.Match(mail.HtmlBody, "href=\"([^\"]+)\"").Groups[1].Value);

    [Fact]
    public async Task An_invitation_emails_the_set_password_link_once()
    {
        var (status, invited, text) = await InviteAsync(await OwnTokenAsync("boss", "acme"), "acme", "new@test");

        status.ShouldBe(HttpStatusCode.Created, text);
        invited!.EmailQueued.ShouldBeTrue();
        var sent = (await SendOutboxAsync()).ShouldHaveSingleItem();
        sent.To.ShouldBe("new@test");
        sent.Subject.ShouldBe("You are invited to Acme");
        LinkIn(sent).ShouldBe(invited.SetPasswordLink!.Url);
        sent.TextBody.ShouldContain(invited.SetPasswordLink.Url);

        // Sent once; the body (a one-time link) is gone from the database.
        (await SendOutboxAsync()).ShouldBeEmpty();
        var row = (await OutboxAsync()).ShouldHaveSingleItem();
        row.SentAt.ShouldNotBeNull();
        row.HtmlBody.ShouldBeEmpty();
        row.TextBody.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_existing_account_gets_a_note_to_sign_in_and_accept()
    {
        var (_, invited, _) = await InviteAsync(await OwnTokenAsync("boss", "acme"), "acme", "platform@test");

        invited!.EmailQueued.ShouldBeTrue();
        var sent = (await SendOutboxAsync()).ShouldHaveSingleItem();
        sent.To.ShouldBe("platform@test");
        LinkIn(sent).ShouldEndWith("/Account/Invitations");
    }

    [Fact]
    public async Task A_fresh_link_is_emailed_too()
    {
        var token = await OwnTokenAsync("boss", "acme");
        var (_, invited, _) = await InviteAsync(token, "acme", "new@test");
        await SendOutboxAsync();

        var (_, link, _) = await PostAsync<Link>(token, $"api/admin/tenants/acme/members/{invited!.UserId}/set-password-link");

        link!.EmailQueued.ShouldBeTrue();
        LinkIn((await SendOutboxAsync()).ShouldHaveSingleItem()).ShouldBe(link.Url);
    }

    [Fact]
    public async Task Forgot_password_emails_a_link_that_replaces_the_password()
    {
        (await _http.GetStringAsync("/Account/Login?culture=en", Ct)).ShouldContain("/Account/ForgotPassword");

        var page = await RequestResetAsync("boss@test");
        page.ShouldContain("a link to choose a new password is on its way");
        var mail = (await SendOutboxAsync()).ShouldHaveSingleItem();
        mail.To.ShouldBe("boss@test");
        mail.Subject.ShouldBe("Reset your password");
        var link = LinkIn(mail);
        link.ShouldContain("reset=true");

        // Asking again at once sends nothing more; an unknown address gets the same answer and no mail.
        (await RequestResetAsync("boss@test")).ShouldContain("is on its way");
        (await RequestResetAsync("nobody@test")).ShouldContain("is on its way");
        (await SendOutboxAsync()).ShouldBeEmpty();

        using (var done = await SubmitAsync(link, NewPassword, NewPassword))
            done.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        (await OwnTokenAsync("boss", "acme", NewPassword)).ShouldNotBeNullOrEmpty();
        (await GetPageAsync(PageOf(link))).ShouldContain("This link has expired or was used already.");
    }

    [Fact]
    public async Task A_failed_send_is_retried_later_and_keeps_its_body()
    {
        _transport.Fail = true;
        await InviteAsync(await OwnTokenAsync("boss", "acme"), "acme", "new@test");

        (await SendOutboxAsync()).ShouldBeEmpty();
        var row = (await OutboxAsync()).ShouldHaveSingleItem();
        row.Attempts.ShouldBe(1);
        row.LastError.ShouldBe("smtp down");
        row.NextAttemptAt.ShouldBeGreaterThan(DateTimeOffset.UtcNow);
        row.HtmlBody.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task The_email_speaks_arabic_right_to_left_by_default()
    {
        // Arabic, the platform default: right to left.
        var (html, _) = MailLayout.Render("عنوان", ["نص"], "زر", "https://id.test/x", [], new CultureInfo("ar"));
        html.ShouldContain("dir=\"rtl\"");
        html.ShouldContain("text-align:right");
        html.ShouldContain("lang=\"ar\"");
    }

    private async Task<string> RequestResetAsync(string email)
    {
        using var get = await _http.GetAsync("/Account/ForgotPassword?culture=en", Ct);
        var html = await get.Content.ReadAsStringAsync(Ct);
        var antiforgery = WebUtility.HtmlDecode(Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value);
        using var post = await _http.PostAsync("/Account/ForgotPassword?culture=en", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgery, ["Email"] = email,
        }), Ct);
        post.StatusCode.ShouldBe(HttpStatusCode.OK, await post.Content.ReadAsStringAsync(Ct));
        return WebUtility.HtmlDecode(await post.Content.ReadAsStringAsync(Ct));
    }

    private sealed class FakeTransport : IMailTransport
    {
        public List<OutgoingMail> Sent { get; } = [];
        public bool Fail { get; set; }
        public bool IsConfigured => true;

        public Task<MailSendResult> SendAsync(OutgoingMail mail, CancellationToken ct = default)
        {
            if (Fail) throw new InvalidOperationException("smtp down");
            lock (Sent) Sent.Add(mail);
            return Task.FromResult(new MailSendResult(null, "250 Ok"));
        }
    }
}

public sealed class MailOptionsTests
{
    [Theory]
    [InlineData("smtp://localhost:5026", "localhost", 5026, MailSecurity.Auto)]
    [InlineData("Endpoint=smtp://mail:1025", "mail", 1025, MailSecurity.Auto)]
    [InlineData("smtps://smtp.example.com", "smtp.example.com", 465, MailSecurity.SslOnConnect)]
    public void A_connection_string_gives_the_host_and_port(string value, string host, int port, MailSecurity security)
    {
        var options = new MailOptions();
        options.ApplyConnectionString(value);
        options.Host.ShouldBe(host);
        options.Port.ShouldBe(port);
        options.Security.ShouldBe(security);
    }

    [Fact]
    public void Mail_is_off_without_a_host_and_a_sender()
    {
        new MailOptions().IsConfigured.ShouldBeFalse();
        new MailOptions { Host = "smtp" }.IsConfigured.ShouldBeFalse();
        new MailOptions { Host = "smtp", FromAddress = "a@b" }.IsConfigured.ShouldBeTrue();
    }
}
