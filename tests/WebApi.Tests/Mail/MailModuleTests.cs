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

        public Task SendAsync(OutgoingMail mail, CancellationToken ct = default)
        {
            Attempts++;
            if (Fail) throw new IOException("connection refused");
            Sent.Add(mail);
            return Task.CompletedTask;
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
