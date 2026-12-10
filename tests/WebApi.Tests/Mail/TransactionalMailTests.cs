using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Tests.Mail;

/// <summary>ITransactionalMail: one message to one address now, laid out like every platform mail, nothing kept.</summary>
public sealed class TransactionalMailTests
{
    private sealed class Transport : IMailTransport
    {
        public bool Configured { get; set; } = true;
        public bool IsConfigured => Configured;
        public List<OutgoingMail> Sent { get; } = [];
        public Task<MailSendResult> SendAsync(OutgoingMail mail, CancellationToken ct = default)
        {
            Sent.Add(mail);
            return Task.FromResult(new MailSendResult(null, "250 Ok"));
        }
    }

    private sealed class FixedTenant : ITenantContext
    {
        public TenantInfo? Tenant { get; } = new("acme", "Acme News", TenantStatus.Active, [], "tenant-data", "acme");
        public string? ResolvedBy => "host";
    }

    private static readonly MailContent Content = new("Confirm your email", ["Press the button."], "Confirm", "https://news.example/newsletter/confirm?token=abc.def");
    private readonly Transport _transport = new();

    private TransactionalMailSender Sender() => new(_transport, new FixedTenant());

    [Fact]
    public async Task A_message_is_sent_at_once_with_the_tenants_name_and_the_link_in_it()
    {
        await Sender().SendAsync(new TransactionalMail("ada@example.com", "audience.confirm", "ar", Content));

        var sent = _transport.Sent.ShouldHaveSingleItem();
        sent.To.ShouldBe("ada@example.com");
        sent.Subject.ShouldBe("Confirm your email");
        sent.FromName.ShouldBe("Acme News");
        sent.Kind.ShouldBe("audience.confirm");
        sent.HtmlBody.ShouldContain("dir=\"rtl\"");
        sent.HtmlBody.ShouldContain("token=abc.def");
        sent.TextBody.ShouldContain("token=abc.def");
        sent.Metadata!.ShouldContainKeyAndValue(MailMetadata.Tenant, "acme");
        sent.Metadata.ShouldNotContainKey(MailMetadata.Message);
    }

    [Fact]
    public async Task Without_a_mail_server_it_throws_and_sends_nothing()
    {
        _transport.Configured = false;
        await Should.ThrowAsync<MailNotConfiguredException>(() => Sender().SendAsync(new TransactionalMail("ada@example.com", "audience.confirm", "en", Content)));
        _transport.Sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-at-sign")]
    [InlineData("a@b@c.com")]
    [InlineData("a b@example.com")]
    [InlineData("a@example.com\r\nBcc: x@example.com")]
    public async Task A_recipient_that_is_not_one_address_is_refused(string to)
    {
        await Should.ThrowAsync<ArgumentException>(() => Sender().SendAsync(new TransactionalMail(to, "audience.confirm", "en", Content)));
        _transport.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Content_that_breaks_the_mail_rules_is_refused()
    {
        var multiLine = Content with { Subject = "a\r\nBcc: x@example.com" };
        await Should.ThrowAsync<ArgumentException>(() => Sender().SendAsync(new TransactionalMail("ada@example.com", "audience.confirm", "en", multiLine)));
        await Should.ThrowAsync<ArgumentException>(() => Sender().SendAsync(new TransactionalMail("ada@example.com", "Bad Kind", "en", Content)));
        _transport.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_address_in_a_note_is_a_link_in_the_html_and_plain_text_in_the_text_part()
    {
        var content = Content with { Notes = ["Unsubscribe any time: https://news.example/newsletter/unsubscribe?token=a.b&lang=en. Thanks <b>"] };
        await Sender().SendAsync(new TransactionalMail("ada@example.com", "audience.confirm", "en", content));

        var sent = _transport.Sent.Single();
        sent.HtmlBody.ShouldContain("<a href=\"https://news.example/newsletter/unsubscribe?token=a.b&amp;lang=en\"");
        sent.HtmlBody.ShouldContain("Thanks &lt;b&gt;");        // the rest is still encoded
        sent.HtmlBody.ShouldNotContain("lang=en.\"");          // the full stop stays outside the link
        sent.TextBody.ShouldContain("unsubscribe?token=a.b&lang=en.");
    }

    [Fact]
    public async Task The_unsubscribe_address_travels_to_the_transport_and_a_bad_one_is_refused()
    {
        await Sender().SendAsync(new TransactionalMail("ada@example.com", "audience.confirm", "en", Content, "https://news.example/newsletter/unsubscribe?token=a.b"));
        _transport.Sent.Single().UnsubscribeUrl.ShouldBe("https://news.example/newsletter/unsubscribe?token=a.b");

        await Sender().SendAsync(new TransactionalMail("ada@example.com", "audience.confirm", "en", Content));
        _transport.Sent[1].UnsubscribeUrl.ShouldBeNull();

        foreach (var bad in new[] { "javascript:alert(1)", "/relative", "https://x.example/a b", "https://x.example/>\r\nBcc: z@example.com" })
            await Should.ThrowAsync<ArgumentException>(() => Sender().SendAsync(new TransactionalMail("ada@example.com", "audience.confirm", "en", Content, bad)));
        _transport.Sent.Count.ShouldBe(2);
    }
}
