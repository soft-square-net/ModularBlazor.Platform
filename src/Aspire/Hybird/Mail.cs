// Outgoing mail (on by default in run mode; Mail:Enabled=false turns it off): a Mailpit container that accepts every
// message over SMTP and shows it in its web inbox (linked from the dashboard as "mail"). Nothing leaves the machine,
// so invitations and password links to any address can be read there.
//
//   identity service ──SMTP──► mailpit ──► inbox UI (http://localhost:5025)
//
// The services get ConnectionStrings:mail (smtp://host:port) and Mail:FromAddress/FromName (src/WebApi/WebApi.Mail).
// Published: no container; a deployment points ConnectionStrings:mail (or Mail:Host/Port/UserName/Password) at its own
// server, such as Mailu or a relay service. Mailpit (MIT) is free to use.

using Microsoft.Extensions.Configuration;

internal sealed class MailStack
{
    private const string MailpitImage = "axllent/mailpit";
    private const string MailpitTag = "v1.34";
    /// <summary>The inbox UI's port on this machine.</summary>
    private const int InboxPort = 5025;
    private const int SmtpPort = 5026;

    private readonly IResourceBuilder<ContainerResource> _mailpit;
    private readonly string _fromAddress;
    private readonly string _fromName;

    private MailStack(IResourceBuilder<ContainerResource> mailpit, string fromAddress, string fromName)
    {
        _mailpit = mailpit;
        _fromAddress = fromAddress;
        _fromName = fromName;
    }

    /// <summary>Adds Mailpit when Mail:Enabled is true (the default) in run mode; null otherwise.</summary>
    public static MailStack? AddIfEnabled(IDistributedApplicationBuilder builder, Deployment deploy)
    {
        var config = builder.Configuration.GetSection("Mail");
        if (deploy.Publishing || !config.GetValue("Enabled", true)) return null;

        var mailpit = builder.AddContainer("mail", MailpitImage, config["ImageTag"] ?? MailpitTag)
            .WithHttpEndpoint(port: InboxPort, targetPort: 8025, name: "http")
            .WithEndpoint(port: SmtpPort, targetPort: 1025, name: "smtp", scheme: "tcp")
            // A dev inbox: any (or no) SMTP login, over plain SMTP.
            .WithEnvironment("MP_SMTP_AUTH_ACCEPT_ANY", "1")
            .WithEnvironment("MP_SMTP_AUTH_ALLOW_INSECURE", "1")
            .WithEnvironment("MP_MAX_MESSAGES", config["MaxMessages"] ?? "2000")
            .WithHttpHealthCheck("/livez", endpointName: "http");
        return new MailStack(mailpit,
            config["FromAddress"] ?? "no-reply@modular.local",
            config["FromName"] ?? "ModularBlazor");
    }

    /// <summary>The mail server and the sender for a service that sends mail.</summary>
    public void Configure<T>(IResourceBuilder<T> service) where T : IResourceWithEnvironment, IResourceWithWaitSupport
    {
        var smtp = _mailpit.GetEndpoint("smtp");
        service
            .WithEnvironment("ConnectionStrings__mail",
                ReferenceExpression.Create($"smtp://{smtp.Property(EndpointProperty.Host)}:{smtp.Property(EndpointProperty.Port)}"))
            .WithEnvironment("Mail__Security", "None")
            .WithEnvironment("Mail__FromAddress", _fromAddress)
            .WithEnvironment("Mail__FromName", _fromName)
            .WaitFor(_mailpit);
    }
}
