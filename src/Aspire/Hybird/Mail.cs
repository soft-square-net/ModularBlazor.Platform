// Outgoing mail. Run mode, on by default (Mail:Enabled=false turns it off), one of two servers (Mail:Server):
//
//   mailpit (default)  a Mailpit container that accepts every message over SMTP and shows it in its web inbox
//                      (http://localhost:5025). Light, starts in seconds.
//   mailu              a real mail server, Mailu (mailu/docker-compose.yml, run with "docker compose up"): admin UI
//                      (http://localhost:5030/admin) and Roundcube webmail (http://localhost:5030/webmail). The services
//                      send to its port 25 without a login (trusted: from its own network); every recipient is rewritten
//                      to the catch-all mailbox admin@modular.internal, read in the webmail. About 8 containers, 1 GB of images.
//
//   identity service, pool replicas ──SMTP──► mailpit | mailu ──► inbox UI / webmail. Nothing leaves the machine.
//
// The services get ConnectionStrings:mail (smtp://host:port), Mail:Security and Mail:FromAddress/FromName
// (src/WebApi/WebApi.Mail).
// Published: no mail container. The services get the deployment's own server from parameters (mail-server,
// mail-username, mail-password, mail-from-address), such as a Mailu installed with Mailu's own Compose files or Helm
// chart, or a relay service: any relay's SMTP endpoint (smtp://email-smtp.eu-west-1.amazonaws.com:587 for Amazon SES),
// or Postmark's API (mail-server postmark://api.postmarkapp.com, mail-password its server token), which reports
// deliveries, bounces and complaints to /api/mail/webhooks/postmark with the password mail-webhook-secret.
// An empty mail-server leaves mail off. Mailpit (MIT) and Mailu (MIT) are free to use.

using Microsoft.Extensions.Configuration;

internal sealed class MailStack
{
    private const string MailpitImage = "axllent/mailpit";
    private const string MailpitTag = "v1.34";
    /// <summary>Mailpit: the inbox UI's port on this machine, and SMTP.</summary>
    private const int InboxPort = 5025;
    private const int SmtpPort = 5026;

    private const string MailuVersion = "2024.06";
    /// <summary>Mailu: the web front (admin, webmail) and SMTP (its port 25), both on 127.0.0.1.</summary>
    private const int MailuHttpPort = 5030;
    private const int MailuSmtpPort = 5031;
    /// <summary>The Compose project, so "docker compose -p modularblazor-mailu down" stops it from anywhere.</summary>
    public const string MailuProject = "modularblazor-mailu";

    private readonly IResourceBuilder<IResource>? _server;
    private readonly Action<IResourceBuilder<IResourceWithEnvironment>> _configure;

    private MailStack(IResourceBuilder<IResource>? server, Action<IResourceBuilder<IResourceWithEnvironment>> configure)
    {
        _server = server;
        _configure = configure;
    }

    /// <summary>
    /// Run mode: Mailpit or Mailu when Mail:Enabled is true (the default); null otherwise. Publish mode: the deployment's
    /// server from parameters, unless Mail:Enabled is false.
    /// </summary>
    public static MailStack? AddIfEnabled(IDistributedApplicationBuilder builder, Deployment deploy)
    {
        var config = builder.Configuration.GetSection("Mail");
        if (!config.GetValue("Enabled", true)) return null;
        var fromName = config["FromName"] ?? "ModularBlazor";

        if (deploy.Publishing) return Published(builder, fromName);

        var server = (config["Server"] ?? "mailpit").Trim().ToLowerInvariant();
        return server switch
        {
            "mailpit" => Mailpit(builder, config, fromName),
            "mailu" => Mailu(builder, config, fromName),
            _ => throw new InvalidOperationException($"Mail:Server is '{config["Server"]}': use mailpit or mailu."),
        };
    }

    private static MailStack Mailpit(IDistributedApplicationBuilder builder, IConfigurationSection config, string fromName)
    {
        var mailpit = builder.AddContainer("mail", MailpitImage, config["ImageTag"] ?? MailpitTag)
            .WithHttpEndpoint(port: InboxPort, targetPort: 8025, name: "http")
            .WithEndpoint(port: SmtpPort, targetPort: 1025, name: "smtp", scheme: "tcp")
            // A dev inbox: any (or no) SMTP login, over plain SMTP.
            .WithEnvironment("MP_SMTP_AUTH_ACCEPT_ANY", "1")
            .WithEnvironment("MP_SMTP_AUTH_ALLOW_INSECURE", "1")
            .WithEnvironment("MP_MAX_MESSAGES", config["MaxMessages"] ?? "2000")
            .WithHttpHealthCheck("/livez", endpointName: "http");
        var smtp = mailpit.GetEndpoint("smtp");
        var fromAddress = config["FromAddress"] ?? "no-reply@modular.local";
        return new MailStack(mailpit, service => service
            .WithEnvironment("ConnectionStrings__mail",
                ReferenceExpression.Create($"smtp://{smtp.Property(EndpointProperty.Host)}:{smtp.Property(EndpointProperty.Port)}"))
            .WithEnvironment("Mail__Security", "None")
            .WithEnvironment("Mail__FromAddress", fromAddress)
            .WithEnvironment("Mail__FromName", fromName));
    }

    private static MailStack Mailu(IDistributedApplicationBuilder builder, IConfigurationSection config, string fromName)
    {
        // Lab values, like the other dev secrets in AppHost.cs; the Mailu data stays in Docker volumes between runs.
        var secretKey = builder.AddParameter("mailu-secret-key", "dev-mailu-secret-key-0001", secret: true);
        var adminPassword = builder.AddParameter("mailu-admin-password", "dev-mailu-admin", secret: true);
        var directory = Path.Combine(builder.AppHostDirectory, "mailu");

        // "docker compose up" in the foreground: the dashboard shows every container's log under "mail". Stopping the
        // lab ends the command; the containers may keep running ("restart: unless-stopped"), and the next start reuses them.
        var mailu = builder.AddExecutable("mail", "docker", directory,
                "compose", "-p", MailuProject, "up", "--remove-orphans", "--no-color")
            .WithEnvironment("MAILU_VERSION", config["ImageTag"] ?? MailuVersion)
            .WithEnvironment("MAILU_SECRET_KEY", secretKey)
            .WithEnvironment("MAILU_ADMIN_PASSWORD", adminPassword)
            .WithEnvironment("MAILU_HTTP_PORT", MailuHttpPort.ToString())
            .WithEnvironment("MAILU_SMTP_PORT", MailuSmtpPort.ToString())
            .WithHttpEndpoint(port: MailuHttpPort, name: "http", isProxied: false)
            .WithUrlForEndpoint("http", url => { url.Url = "/webmail"; url.DisplayText = "Webmail (admin@modular.internal)"; })
            .WithUrl("http://localhost:" + MailuHttpPort + "/admin", "Mailu admin")
            .WithHttpHealthCheck("/health", statusCode: 204, endpointName: "http"); // Mailu's front answers 204
        // Not an address in modular.internal: Mailu refuses one of its own accounts as the sender without a login.
        var fromAddress = config["FromAddress"] ?? "no-reply@modular.local";
        return new MailStack(mailu, service => service
            .WithEnvironment("ConnectionStrings__mail", "smtp://localhost:" + MailuSmtpPort)
            .WithEnvironment("Mail__Security", "None")
            .WithEnvironment("Mail__FromAddress", fromAddress)
            .WithEnvironment("Mail__FromName", fromName));
    }

    private static MailStack Published(IDistributedApplicationBuilder builder, string fromName)
    {
        // smtp://host:587 (STARTTLS when offered), smtps://host:465 or postmark://api.postmarkapp.com; empty: no mail.
        var server = builder.AddParameter("mail-server");
        var userName = builder.AddParameter("mail-username");
        // The SMTP password, or Postmark's server token.
        var password = builder.AddParameter("mail-password", secret: true);
        var fromAddress = builder.AddParameter("mail-from-address");
        // The password of the relay's delivery webhook; empty: no webhook (the log stops at Sent).
        var webhookSecret = builder.AddParameter("mail-webhook-secret", secret: true);
        return new MailStack(null, service => service
            .WithEnvironment("ConnectionStrings__mail", server)
            .WithEnvironment("Mail__UserName", userName)
            .WithEnvironment("Mail__Password", password)
            .WithEnvironment("Mail__FromAddress", fromAddress)
            .WithEnvironment("Mail__FromName", fromName)
            .WithEnvironment("Mail__WebhookSecret", webhookSecret));
    }

    /// <summary>The mail server and the sender for a service that sends mail.</summary>
    public void Configure<T>(IResourceBuilder<T> service) where T : class, IResourceWithEnvironment, IResourceWithWaitSupport
    {
        _configure(service); // IResourceBuilder<T> is covariant
        if (_server is not null) service.WaitFor(_server);
    }
}
