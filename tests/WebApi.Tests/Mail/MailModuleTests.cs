using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Mail;
using soft.square.net.WebApi.Modules.Core.Mail;

namespace soft.square.net.WebApi.Tests.Mail;

/// <summary>
/// The "mail" core module: requests become one message per member (addresses looked up by id, the tenant's language and
/// name), members without an address and suspended ones are skipped, the workers send due messages once and retry
/// failures, and the settings keep the sender within the deployment's domains.
/// </summary>
public sealed class MailModuleTests : IAsyncLifetime
{
    private static readonly TenantInfo Acme = new("acme", "Acme News", TenantStatus.Active, [], "tenant-data", "acme");
    private static readonly TenantInfo Globex = new("globex", "Globex", TenantStatus.Active, [], "tenant-data", "globex");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly FakeTransport _transport = new();
    private readonly FakeAddresses _addresses = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly MailOptions _mail = new() { Host = "smtp.test", FromAddress = "no-reply@platform.test", AllowedFromDomains = ["news.test"] };
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync();
        _addresses.Add("acme", new MemberAddress("mona", "mona@acme.test", "منى", Active: true));
        _addresses.Add("acme", new MemberAddress("sami", "sami@acme.test", "Sami", Active: false));
        _addresses.Add("globex", new MemberAddress("gina", "gina@globex.test", "Gina", Active: true));

        var services = new ServiceCollection();
        services.AddScoped<TestTenant>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TestTenant>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<TestTenant>());
        services.AddScoped(sp => new MailDb(new DbContextOptionsBuilder<MailDb>().UseSqlite(_connection).Options, sp.GetRequiredService<ITenantContext>()));
        services.AddScoped<MailQueue>();
        services.AddScoped<MailPreferences>();
        services.AddSingleton(sp => new MailDeliveryReports(sp, sp.GetRequiredService<ITenantDirectory>(), _clock, NullLogger<MailDeliveryReports>.Instance));
        services.AddSingleton<IMailTransport>(_transport);
        services.AddSingleton<IMemberAddresses>(_addresses);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<IOptionsMonitor<MailOptions>>(new FixedOptions(_mail));
        services.AddSingleton<ITenantDirectory>(new Directory([Acme, Globex]));
        services.AddSingleton(Options.Create(new MailWorkerOptions { MaxAttempts = 3, BatchSize = 10 }));
        services.AddSingleton<MailSender>(sp => new MailSender(sp, sp.GetRequiredService<ITenantDirectory>(), _transport,
            sp.GetRequiredService<IOptionsMonitor<MailOptions>>(), sp.GetRequiredService<IOptions<MailWorkerOptions>>(), _clock,
            NullLogger<MailSender>.Instance));
        _services = services.BuildServiceProvider();

        await using var scope = _services.CreateTenantScope(Acme);
        await scope.ServiceProvider.GetRequiredService<MailDb>().Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_request_queues_one_message_per_member_in_the_tenants_language_with_its_name()
    {
        var queued = await EnqueueAsync(Acme, Request(["mona", "mona", "sami", "ghost"]));

        queued.Queued.ShouldBe(1);
        queued.Skips.ShouldBe([new MailSkip("sami", MailSkipReasons.Suspended), new MailSkip("ghost", MailSkipReasons.NoAddress)], ignoreOrder: true);
        var rows = await MessagesAsync(Acme);
        rows.Count.ShouldBe(3);
        var mona = rows.Single(m => m.UserId == "mona");
        mona.Status.ShouldBe(MailStatus.Queued);
        mona.ToAddress.ShouldBe("mona@acme.test");
        mona.Subject.ShouldBe("مهمة جديدة");
        mona.Language.ShouldBe("ar");
        mona.Source.ShouldBe("content");
        mona.RequestedBy.ShouldBe("editor");
        mona.HtmlBody.ShouldNotBeNull();
        mona.HtmlBody.ShouldContain("dir=\"rtl\"");
        mona.HtmlBody.ShouldContain("Acme News");
        mona.HtmlBody.ShouldContain("https://news.acme.test/posts/42");
        rows.Where(m => m.UserId != "mona").ShouldAllBe(m => m.Status == MailStatus.Skipped && m.HtmlBody == null);
    }

    [Fact]
    public async Task The_tenants_mail_language_and_sender_name_are_used()
    {
        await SaveSettingsAsync(Acme, new MailTenantSettings { TenantId = "acme", Language = "en", FromName = "Acme Desk" });

        await EnqueueAsync(Acme, Request(["mona"]));

        var mona = (await MessagesAsync(Acme)).Single();
        mona.Subject.ShouldBe("New task");
        mona.Language.ShouldBe("en");
        mona.HtmlBody!.ShouldContain("dir=\"ltr\"");
        mona.HtmlBody.ShouldContain("Acme Desk");
        mona.HtmlBody.ShouldNotContain("Acme News");
    }

    [Fact]
    public async Task Without_a_server_or_with_mail_off_everything_is_skipped_without_asking_for_addresses()
    {
        _transport.Configured = false;
        (await EnqueueAsync(Acme, Request(["mona"]))).Skips.Single().Reason.ShouldBe(MailSkipReasons.NoServer);

        _transport.Configured = true;
        await SaveSettingsAsync(Acme, new MailTenantSettings { TenantId = "acme", Enabled = false });
        (await EnqueueAsync(Acme, Request(["mona"]))).Skips.Single().Reason.ShouldBe(MailSkipReasons.Disabled);

        _addresses.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Addresses_come_from_the_requests_tenant_only()
    {
        var queued = await EnqueueAsync(Acme, Request(["gina"])); // a member of globex, not of acme

        queued.Queued.ShouldBe(0);
        queued.Skips.Single().Reason.ShouldBe(MailSkipReasons.NoAddress);
    }

    [Fact]
    public async Task The_worker_sends_due_messages_once_from_the_tenant_and_forgets_their_bodies()
    {
        await SaveSettingsAsync(Acme, new MailTenantSettings { TenantId = "acme", FromAddress = "desk@news.test", ReplyTo = "editors@acme.test" });
        await EnqueueAsync(Acme, Request(["mona"]));
        var sender = _services.GetRequiredService<MailSender>();

        (await sender.SendDueAsync(Acme, Ct)).ShouldBe(1);
        (await sender.SendDueAsync(Acme, Ct)).ShouldBe(0);

        var sent = _transport.Sent.ShouldHaveSingleItem();
        sent.To.ShouldBe("mona@acme.test");
        sent.ToName.ShouldBe("منى");
        sent.FromName.ShouldBe("Acme News");
        sent.FromAddress.ShouldBe("desk@news.test");
        sent.ReplyTo.ShouldBe("editors@acme.test");
        sent.TextBody.ShouldContain("https://news.acme.test/posts/42");
        var row = (await MessagesAsync(Acme)).Single();
        row.Status.ShouldBe(MailStatus.Sent);
        row.SentAt.ShouldBe(_clock.GetUtcNow());
        row.HtmlBody.ShouldBeNull();
        row.TextBody.ShouldBeNull();
    }

    [Fact]
    public async Task A_sender_address_outside_the_allowed_domains_is_not_used()
    {
        await SaveSettingsAsync(Acme, new MailTenantSettings { TenantId = "acme", FromAddress = "boss@bank.test" });
        await EnqueueAsync(Acme, Request(["mona"]));

        await _services.GetRequiredService<MailSender>().SendDueAsync(Acme, Ct);

        _transport.Sent.Single().FromAddress.ShouldBeNull(); // the deployment's own
    }

    [Fact]
    public async Task A_failure_is_retried_later_and_given_up_after_the_last_attempt()
    {
        await EnqueueAsync(Acme, Request(["mona"]));
        var sender = _services.GetRequiredService<MailSender>();
        _transport.Fail = true;

        (await sender.SendDueAsync(Acme, Ct)).ShouldBe(0);
        var row = (await MessagesAsync(Acme)).Single();
        row.Status.ShouldBe(MailStatus.Queued);
        row.Attempts.ShouldBe(1);
        row.LastError!.ShouldContain("connection refused");
        row.NextAttemptAt.ShouldBe(_clock.GetUtcNow() + TimeSpan.FromSeconds(30));

        (await sender.SendDueAsync(Acme, Ct)).ShouldBe(0); // not due yet
        _transport.Attempts.ShouldBe(1);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await sender.SendDueAsync(Acme, Ct);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await sender.SendDueAsync(Acme, Ct);

        row = (await MessagesAsync(Acme)).Single();
        row.Status.ShouldBe(MailStatus.Failed);
        row.Attempts.ShouldBe(3);
        row.HtmlBody.ShouldBeNull();
        _transport.Attempts.ShouldBe(3);
    }

    [Fact]
    public async Task A_message_another_worker_holds_is_left_alone_until_its_lock_ends()
    {
        await EnqueueAsync(Acme, Request(["mona"]));
        await using (var scope = _services.CreateTenantScope(Acme))
        {
            var db = scope.ServiceProvider.GetRequiredService<MailDb>();
            var row = await db.Messages.SingleAsync(Ct);
            row.LockedUntil = _clock.GetUtcNow() + TimeSpan.FromMinutes(2);
            await db.SaveChangesAsync(Ct);
        }
        var sender = _services.GetRequiredService<MailSender>();

        (await sender.SendDueAsync(Acme, Ct)).ShouldBe(0);
        _clock.Advance(TimeSpan.FromMinutes(3));
        (await sender.SendDueAsync(Acme, Ct)).ShouldBe(1);
    }

    [Fact]
    public void Requests_are_checked_before_they_are_published()
    {
        Request(["mona"]).Problem().ShouldBeNull();
        Request([]).Problem().ShouldNotBeNull();
        Request(Enumerable.Range(0, MailRequest.MaxRecipients + 1).Select(i => $"u{i}").ToArray()).Problem().ShouldNotBeNull();
        (Request(["mona"]) with { Kind = "Content Assigned" }).Problem().ShouldNotBeNull();
        (Request(["mona"]) with { Content = new Dictionary<string, MailContent>() }).Problem().ShouldNotBeNull();
        Content("a\nb").Problem().ShouldNotBeNull(); // a subject is one line
        (Request(["mona"]) with
        {
            Content = new Dictionary<string, MailContent> { ["en"] = new("Hi", ["x"], "Open", "javascript:alert(1)") }
        }).Problem().ShouldNotBeNull();

        static MailRequest Content(string subject) =>
            new(["mona"], "content.x", new Dictionary<string, MailContent> { ["en"] = new(subject, ["x"]) });
    }

    [Fact]
    public void Settings_keep_the_sender_in_the_deployments_domains()
    {
        MailEndpoints.Check(new MailSettingsDto(true, "Acme", "desk@news.test", "editors@acme.test", "ar"), _mail).ShouldBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, "Acme", "desk@NEWS.test", null, "en"), _mail).ShouldBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, "boss@bank.test", null, "ar"), _mail).ShouldNotBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, "desk@sub.news.test", null, "ar"), _mail).ShouldNotBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, "A\r\nBcc: x@y.test", null, null, "ar"), _mail).ShouldNotBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, null, "not an address", "ar"), _mail).ShouldNotBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, null, null, "arabic!"), _mail).ShouldNotBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, "desk@news.test", null, "ar"), new MailOptions()).ShouldNotBeNull(); // no domains
    }

    [Fact]
    public void The_layout_encodes_text_and_leaves_out_an_empty_button()
    {
        var (html, text) = MailLayout.Render(new MailBody("<b>Hi</b>", ["a & b"], Brand: "Acme"), System.Globalization.CultureInfo.GetCultureInfo("en"));

        html.ShouldContain("&lt;b&gt;Hi&lt;/b&gt;");
        html.ShouldContain("a &amp; b");
        html.ShouldNotContain("<a href");
        text.ShouldStartWith("Acme");
    }

    [Fact]
    public void Backoff_doubles_from_30_seconds_up_to_an_hour()
    {
        MailSender.Backoff(1).ShouldBe(TimeSpan.FromSeconds(30));
        MailSender.Backoff(2).ShouldBe(TimeSpan.FromMinutes(1));
        MailSender.Backoff(4).ShouldBe(TimeSpan.FromMinutes(4));
        MailSender.Backoff(20).ShouldBe(TimeSpan.FromHours(1));
    }

    [Fact]
    public async Task Members_who_turned_a_kind_off_are_skipped_unless_the_mail_is_essential()
    {
        await using (var scope = _services.CreateTenantScope(Acme))
        {
            var preferences = scope.ServiceProvider.GetRequiredService<MailPreferences>();
            (await preferences.SetAsync("mona", new MailPreferencesDto(false, [new MailKindChoice("content.task-assigned", true)]), Ct)).ShouldBeNull();
        }

        (await EnqueueAsync(Acme, Request(["mona"]))).Skips.Single().Reason.ShouldBe(MailSkipReasons.OptedOut);
        (await EnqueueAsync(Acme, Request(["mona"]) with { Kind = "content.other" })).Queued.ShouldBe(1);
        (await EnqueueAsync(Acme, Request(["mona"]) with { Essential = true })).Queued.ShouldBe(1);

        await using (var scope = _services.CreateTenantScope(Acme))
        {
            var preferences = scope.ServiceProvider.GetRequiredService<MailPreferences>();
            (await preferences.SetAsync("mona", new MailPreferencesDto(true, []), Ct)).ShouldBeNull();
            var mine = await preferences.GetAsync("mona", Ct);
            mine.AllOff.ShouldBeTrue();
            mine.Kinds.Select(k => k.Kind).ShouldBe(["content.other", "content.task-assigned", "mail.message"]); // never essential ones
            mine.Kinds.ShouldAllBe(k => !k.Off);
            (await preferences.SetAsync("mona", new MailPreferencesDto(false, [new MailKindChoice("Not A Kind", true)]), Ct)).ShouldNotBeNull();
        }
        (await EnqueueAsync(Acme, Request(["mona"]) with { Kind = "content.other" })).Skips.Single().Reason.ShouldBe(MailSkipReasons.OptedOut);
        (await EnqueueAsync(Acme, Request(["mona"]) with { Essential = true })).Queued.ShouldBe(1);
    }

    [Fact]
    public async Task Suppressed_addresses_get_nothing_even_when_already_queued()
    {
        await EnqueueAsync(Acme, Request(["mona"]));
        await using (var scope = _services.CreateTenantScope(Acme))
        {
            var db = scope.ServiceProvider.GetRequiredService<MailDb>();
            db.Suppressions.Add(new MailSuppression { TenantId = "acme", Address = "mona@acme.test", CreatedAt = _clock.GetUtcNow() });
            await db.SaveChangesAsync(Ct);
        }

        (await _services.GetRequiredService<MailSender>().SendDueAsync(Acme, Ct)).ShouldBe(0);
        _transport.Attempts.ShouldBe(0);
        var row = (await MessagesAsync(Acme)).Single();
        row.Status.ShouldBe(MailStatus.Skipped);
        row.LastError.ShouldBe(MailSkipReasons.Suppressed);
        row.HtmlBody.ShouldBeNull();

        (await EnqueueAsync(Acme, Request(["mona"]))).Skips.Single().Reason.ShouldBe(MailSkipReasons.Suppressed);
    }

    [Fact]
    public async Task The_tenants_wording_and_look_dress_the_modules_text()
    {
        await SaveSettingsAsync(Acme, new MailTenantSettings { TenantId = "acme", Language = "en", AccentColor = "#0a7f3f", Footer = "Acme News, 1 Main St." });
        await using (var scope = _services.CreateTenantScope(Acme))
        {
            var db = scope.ServiceProvider.GetRequiredService<MailDb>();
            db.Templates.Add(new MailTemplate
            {
                TenantId = "acme", Kind = "content.task-assigned", Language = "en", Subject = "{tenant}: {subject}", Intro = "Hello {name},",
            });
            await db.SaveChangesAsync(Ct);
        }
        _addresses.Add("acme", new MemberAddress("omar", "omar@acme.test", "Omar", Active: true));

        await EnqueueAsync(Acme, Request(["mona", "omar"]));

        var rows = await MessagesAsync(Acme);
        var omar = rows.Single(m => m.UserId == "omar");
        omar.Subject.ShouldBe("Acme News: New task");
        omar.HtmlBody!.ShouldContain("Hello Omar,");
        omar.HtmlBody.ShouldContain("You have a new task.");
        omar.HtmlBody.ShouldContain("#0a7f3f");
        omar.HtmlBody.ShouldNotContain(MailLayout.DefaultAccent);
        omar.HtmlBody.ShouldContain("Acme News, 1 Main St.");
        omar.TextBody!.ShouldContain("Acme News, 1 Main St.");
        rows.Single(m => m.UserId == "mona").HtmlBody!.ShouldContain("Hello منى,");
    }

    [Fact]
    public async Task Relay_reports_mark_delivery_bounces_and_complaints_and_suppress_dead_addresses()
    {
        _addresses.Add("acme", new MemberAddress("omar", "Omar@Acme.test", "Omar", Active: true));
        await EnqueueAsync(Acme, Request(["mona", "omar"]));
        await _services.GetRequiredService<MailSender>().SendDueAsync(Acme, Ct);
        var rows = await MessagesAsync(Acme);
        var mona = rows.Single(m => m.UserId == "mona");
        var omar = rows.Single(m => m.UserId == "omar");
        mona.ProviderId.ShouldNotBeNull();
        mona.ServerResponse.ShouldBe("250 Ok");
        var sent = _transport.Sent.Single(m => m.To == "mona@acme.test");
        sent.Kind.ShouldBe("content.task-assigned");
        sent.Metadata!["tenant"].ShouldBe("acme");
        sent.Metadata["message"].ShouldBe(mona.Id.ToString());
        var reports = _services.GetRequiredService<MailDeliveryReports>();

        var delivery = MailDeliveryReports.FromPostmark(Json($$"""
            {"RecordType":"Delivery","MessageID":"{{mona.ProviderId}}","Recipient":"mona@acme.test","DeliveredAt":"2026-12-08T09:01:00Z",
             "Metadata":{"tenant":"acme","message":"{{mona.Id}}" } }
            """)).ShouldNotBeNull();
        (await reports.ApplyAsync(delivery, Ct)).ShouldBeTrue();
        (await reports.ApplyAsync(delivery with { ProviderId = "someone-else" }, Ct)).ShouldBeFalse();
        (await reports.ApplyAsync(delivery with { TenantId = "globex" }, Ct)).ShouldBeFalse();

        var bounce = MailDeliveryReports.FromPostmark(Json($$"""
            {"RecordType":"Bounce","Type":"HardBounce","Description":"The server was unable to deliver your message","Inactive":true,
             "MessageID":"{{omar.ProviderId}}","Email":"omar@acme.test","BouncedAt":"2026-12-08T09:02:00Z","Metadata":{"tenant":"acme","message":"{{omar.Id}}" } }
            """)).ShouldNotBeNull();
        bounce.Suppress.ShouldBeTrue();
        (await reports.ApplyAsync(bounce, Ct)).ShouldBeTrue();

        rows = await MessagesAsync(Acme);
        rows.Single(m => m.UserId == "mona").Status.ShouldBe(MailStatus.Delivered);
        var bounced = rows.Single(m => m.UserId == "omar");
        bounced.Status.ShouldBe(MailStatus.Bounced);
        bounced.LastError!.ShouldStartWith("HardBounce");
        bounced.ReportedAt.ShouldBe(new DateTimeOffset(2026, 12, 8, 9, 2, 0, TimeSpan.Zero));
        await using (var scope = _services.CreateTenantScope(Acme))
        {
            var suppression = await scope.ServiceProvider.GetRequiredService<MailDb>().Suppressions.SingleAsync(Ct);
            suppression.Address.ShouldBe("omar@acme.test");
            suppression.Reason.ShouldBe(MailSuppressionReasons.Bounce);
            suppression.MessageId.ShouldBe(omar.Id);
        }

        // A complaint after the delivery report wins; a late delivery report never hides it.
        var complaint = MailDeliveryReports.FromPostmark(Json($$"""
            {"RecordType":"SpamComplaint","MessageID":"{{mona.ProviderId}}","Email":"mona@acme.test","Metadata":{"tenant":"acme","message":"{{mona.Id}}" } }
            """)).ShouldNotBeNull();
        await reports.ApplyAsync(complaint, Ct);
        await reports.ApplyAsync(delivery, Ct);
        (await MessagesAsync(Acme)).Single(m => m.UserId == "mona").Status.ShouldBe(MailStatus.Complained);

        MailDeliveryReports.FromPostmark(Json("""{"RecordType":"Open","MessageID":"x","Metadata":{"tenant":"acme","message":"00000000-0000-0000-0000-000000000001"}}""")).ShouldBeNull();
        MailDeliveryReports.FromPostmark(Json("""{"RecordType":"Delivery","MessageID":"x"}""")).ShouldBeNull(); // not ours (identity's own mail)
        MailDeliveryReports.FromPostmark(Json("""{"RecordType":"Bounce","Type":"SoftBounce","MessageID":"x","Metadata":{"tenant":"acme","message":"00000000-0000-0000-0000-000000000001"}}"""))!
            .Suppress.ShouldBeFalse();
    }

    [Fact]
    public async Task A_relay_that_refuses_for_good_fails_the_message_at_once()
    {
        await EnqueueAsync(Acme, Request(["mona"]));
        _transport.Refuse = true;

        await _services.GetRequiredService<MailSender>().SendDueAsync(Acme, Ct);

        var row = (await MessagesAsync(Acme)).Single();
        row.Status.ShouldBe(MailStatus.Failed);
        row.Attempts.ShouldBe(1);
    }

    [Fact]
    public void Settings_and_templates_check_the_look_and_the_wording()
    {
        MailEndpoints.Check(new MailSettingsDto(true, null, null, null, "ar", AccentColor: "#0A7F3F", Footer: "x"), _mail).ShouldBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, null, null, "ar", AccentColor: "red"), _mail).ShouldNotBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, null, null, "ar", AccentColor: "#fff\" onload=\""), _mail).ShouldNotBeNull();
        MailEndpoints.Check(new MailSettingsDto(true, null, null, null, "ar", Footer: new string('x', 501)), _mail).ShouldNotBeNull();

        MailTemplateEndpoints.Check(new MailTemplateDto("content.task-assigned", "ar", "{subject}", null)).ShouldBeNull();
        MailTemplateEndpoints.Check(new MailTemplateDto("Content", "ar", null, null)).ShouldNotBeNull();
        MailTemplateEndpoints.Check(new MailTemplateDto("content.x", "arabic", null, null)).ShouldNotBeNull();
        MailTemplateEndpoints.Check(new MailTemplateDto("content.x", "en", "a\r\nBcc: x@y.test", null)).ShouldNotBeNull();
    }

    [Fact]
    public void The_webhook_takes_basic_authentication_with_the_secret()
    {
        static Microsoft.AspNetCore.Http.HttpRequest With(string? header)
        {
            var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            if (header is not null) http.Request.Headers.Authorization = header;
            return http.Request;
        }
        static string Basic(string value) => "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value));

        MailDeliveryEndpoints.Authorized(With(Basic("postmark:s3cret-value")), "s3cret-value").ShouldBeTrue();
        MailDeliveryEndpoints.Authorized(With(Basic("postmark:wrong")), "s3cret-value").ShouldBeFalse();
        MailDeliveryEndpoints.Authorized(With(Basic("no-colon")), "s3cret-value").ShouldBeFalse();
        MailDeliveryEndpoints.Authorized(With("Basic !!!"), "s3cret-value").ShouldBeFalse();
        MailDeliveryEndpoints.Authorized(With(null), "s3cret-value").ShouldBeFalse();
    }

    [Fact]
    public void A_postmark_connection_string_chooses_postmark()
    {
        var o = new MailOptions { FromAddress = "no-reply@platform.test", Password = "token-1" };
        o.ApplyConnectionString("postmark://api.postmarkapp.com");
        o.Transport.ShouldBe(MailTransportKind.Postmark);
        o.Postmark.BaseUrl.ShouldBe("https://api.postmarkapp.com");
        o.PostmarkToken.ShouldBe("token-1");
        o.IsConfigured.ShouldBeTrue();
        new MailOptions { Transport = MailTransportKind.Postmark, Host = "smtp.test", FromAddress = "a@b.test" }.IsConfigured.ShouldBeFalse(); // no token
    }

    [Fact]
    public async Task The_postmark_transport_posts_the_message_with_its_tag_and_metadata()
    {
        var handler = new RecordingHandler("""{"ErrorCode":0,"Message":"OK","MessageID":"b7bc2f4a-e38e-4336-af7d-e6c392c2f817"}""");
        var transport = Postmark(handler);

        var result = await transport.SendAsync(new OutgoingMail("mona@acme.test", "مهمة جديدة", "<p>x</p>", "x", "منى")
        {
            FromName = "Acme News", Kind = "content.task-assigned",
            Metadata = new Dictionary<string, string> { ["tenant"] = "acme", ["message"] = "m-1" },
        }, Ct);

        result.ProviderMessageId.ShouldBe("b7bc2f4a-e38e-4336-af7d-e6c392c2f817");
        handler.Uri!.ToString().ShouldBe("https://relay.test/email");
        handler.Token.ShouldBe("token-1");
        using var body = System.Text.Json.JsonDocument.Parse(handler.Body!);
        body.RootElement.GetProperty("Tag").GetString().ShouldBe("content.task-assigned");
        body.RootElement.GetProperty("Metadata").GetProperty("tenant").GetString().ShouldBe("acme");
        body.RootElement.GetProperty("MessageStream").GetString().ShouldBe("outbound");
        body.RootElement.GetProperty("From").GetString()!.ShouldContain("no-reply@platform.test");
        body.RootElement.GetProperty("TrackOpens").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task The_postmark_transport_says_when_retrying_cant_help()
    {
        var inactive = Postmark(new RecordingHandler("""{"ErrorCode":406,"Message":"You tried to send to a recipient that has been marked as inactive."}""",
            System.Net.HttpStatusCode.UnprocessableEntity));
        var refused = await Should.ThrowAsync<MailRelayException>(() => inactive.SendAsync(new OutgoingMail("a@b.test", "s", "h", "t"), Ct));
        refused.Permanent.ShouldBeTrue();

        var down = Postmark(new RecordingHandler("""{"ErrorCode":0,"Message":"busy"}""", System.Net.HttpStatusCode.ServiceUnavailable));
        (await Should.ThrowAsync<MailRelayException>(() => down.SendAsync(new OutgoingMail("a@b.test", "s", "h", "t"), Ct))).Permanent.ShouldBeFalse();
    }

    [Fact]
    public async Task The_postmark_transport_sends_the_list_unsubscribe_header_only_when_there_is_an_address()
    {
        var with = new RecordingHandler("""{"ErrorCode":0,"Message":"OK","MessageID":"m-1"}""");
        await Postmark(with).SendAsync(new OutgoingMail("a@b.test", "s", "h", "t") { UnsubscribeUrl = "https://news.example/u?token=x" }, Ct);
        Json(with.Body!).GetProperty("Headers")[0].GetProperty("Name").GetString().ShouldBe("List-Unsubscribe");
        Json(with.Body!).GetProperty("Headers")[0].GetProperty("Value").GetString().ShouldBe("<https://news.example/u?token=x>");

        var without = new RecordingHandler("""{"ErrorCode":0,"Message":"OK","MessageID":"m-2"}""");
        await Postmark(without).SendAsync(new OutgoingMail("a@b.test", "s", "h", "t"), Ct);
        Json(without.Body!).TryGetProperty("Headers", out _).ShouldBeFalse();
    }

    private static PostmarkMailTransport Postmark(RecordingHandler handler) =>
        new(new HandlerFactory(handler), new FixedOptions(new MailOptions
        {
            Transport = MailTransportKind.Postmark, FromAddress = "no-reply@platform.test", Password = "token-1",
            Postmark = new PostmarkOptions { BaseUrl = "https://relay.test" },
        }), NullLogger<PostmarkMailTransport>.Instance);

    private static System.Text.Json.JsonElement Json(string json) => System.Text.Json.JsonDocument.Parse(json).RootElement.Clone();

    private sealed class RecordingHandler(string answer, System.Net.HttpStatusCode status = System.Net.HttpStatusCode.OK) : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }
        public string? Token { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Uri = request.RequestUri;
            Token = request.Headers.GetValues("X-Postmark-Server-Token").Single();
            Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json") };
        }
    }

    private sealed class HandlerFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static MailRequest Request(string[] userIds) => new(userIds, "content.task-assigned", new Dictionary<string, MailContent>
    {
        ["en"] = new("New task", ["You have a new task."], "Open", "https://news.acme.test/posts/42"),
        ["ar"] = new("مهمة جديدة", ["لديك مهمة جديدة."], "فتح", "https://news.acme.test/posts/42"),
    }, "editor");

    private async Task<MailQueued> EnqueueAsync(TenantInfo tenant, MailRequest request)
    {
        await using var scope = _services.CreateTenantScope(tenant);
        var queued = await scope.ServiceProvider.GetRequiredService<MailQueue>().EnqueueAsync(request, "content", Ct);
        await scope.ServiceProvider.GetRequiredService<MailDb>().SaveChangesAsync(Ct);
        return queued;
    }

    private async Task SaveSettingsAsync(TenantInfo tenant, MailTenantSettings settings)
    {
        await using var scope = _services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<MailDb>();
        await db.Settings.ExecuteDeleteAsync(Ct);
        db.Settings.Add(settings);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<MailMessage>> MessagesAsync(TenantInfo tenant)
    {
        await using var scope = _services.CreateTenantScope(tenant);
        return await scope.ServiceProvider.GetRequiredService<MailDb>().Messages.AsNoTracking().ToListAsync(Ct);
    }

    private sealed class TestTenant : ITenantContext, ITenantScopeInitializer
    {
        public TenantInfo? Tenant { get; private set; }
        public string? ResolvedBy { get; private set; }

        public void Use(TenantInfo tenant, string resolvedBy) => (Tenant, ResolvedBy) = (tenant, resolvedBy);
    }

    private sealed class Directory(IReadOnlyCollection<TenantInfo> tenants) : ITenantDirectory
    {
        public IReadOnlyCollection<TenantInfo> All => tenants;
        public TenantInfo? Find(string id) => tenants.FirstOrDefault(t => t.Id == id);
        public TenantInfo? FindByHost(string host) => null;
        public Task NotifyChangedAsync(string tenantId, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeTransport : IMailTransport
    {
        public bool Configured { get; set; } = true;
        public bool Fail { get; set; }
        public int Attempts { get; private set; }
        public List<OutgoingMail> Sent { get; } = [];
        public bool IsConfigured => Configured;

        public bool Refuse { get; set; }

        public Task<MailSendResult> SendAsync(OutgoingMail mail, CancellationToken ct = default)
        {
            Attempts++;
            if (Fail) throw new IOException("connection refused");
            if (Refuse) throw new MailRelayException("inactive recipient", 406, permanent: true);
            Sent.Add(mail);
            return Task.FromResult(new MailSendResult($"pm-{Sent.Count}", "250 Ok"));
        }
    }

    private sealed class FakeAddresses : IMemberAddresses
    {
        private readonly List<(string Tenant, MemberAddress Address)> _all = [];
        public int Calls { get; private set; }
        public bool IsAvailable => true;

        public void Add(string tenant, MemberAddress address) => _all.Add((tenant, address));

        public Task<IReadOnlyList<MemberAddress>> ResolveAsync(string tenantId, IReadOnlyCollection<string> userIds, CancellationToken ct = default)
        {
            Calls++;
            if (userIds.Count > IMemberAddresses.MaxIds) throw new ArgumentException("too many");
            return Task.FromResult<IReadOnlyList<MemberAddress>>(
                _all.Where(a => a.Tenant == tenantId && userIds.Contains(a.Address.UserId)).Select(a => a.Address).ToList());
        }
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class FixedOptions(MailOptions value) : IOptionsMonitor<MailOptions>
    {
        public MailOptions CurrentValue => value;
        public MailOptions Get(string? name) => value;
        public IDisposable? OnChange(Action<MailOptions, string?> listener) => null;
    }
}
