using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;

namespace soft.square.net.WebApi.Modules.Core.Mail;

/// <summary>
/// Core module "mail" (ships with every WebApi release): the tenant's outgoing mail.
/// <list type="bullet">
/// <item>Any module asks it to email members with the integration event <see cref="MailEvents.Requested"/>
/// (<see cref="MailRequestExtensions.RequestMail"/>), sent once that module's changes commit. It names members by user
/// id: this module looks their addresses up on the identity service (<see cref="IMemberAddresses"/>), lays the text out
/// in the tenant's language with its name, and queues one message per member.</item>
/// <item>Its workers (<see cref="MailSender"/>, on every replica that loads it) send the queue with the host's mail server
/// (<c>Mail</c> settings or <c>ConnectionStrings:mail</c>), with retries; the queue is also the tenant's mail log.</item>
/// <item><c>/api/mail</c>: the status of the server, the tenant's settings and look, its wording of each kind of message
/// (templates), a test message to oneself, a message to members, the log and the suppression list; each under its
/// permission (<see cref="MailPermissions"/>). <c>/api/mail/preferences</c>: each member's own choice of the mail they
/// get (no permission).</item>
/// <item>A relay that reports deliveries (Postmark) posts them to <c>/api/mail/webhooks/postmark</c>: the log shows
/// Delivered, Bounced or Complained, and dead or complaining addresses are suppressed.</item>
/// </list>
/// The identity service sends its own messages (invitations, password links) itself, since it is not a WebApi pool.
/// </summary>
public sealed class MailModule : IRuntimeModule
{
    public const string Id = "mail";

    public ModuleManifest Manifest { get; } = new(Id, "Mail", "1.0.0", "mail")
    {
        Description = "Core module: the tenant's outgoing mail. Modules ask it to email members by user id (mail.requested.v1); it queues, sends with retries, keeps a log with delivery reports, and honours members' choices and the suppression list.",
        Permissions =
        [
            new PermissionDefinition(MailPermissions.Send, "Email members of the tenant.") { BlockedWhileActing = true },
            new PermissionDefinition(MailPermissions.LogRead, "Read the tenant's mail log and suppression list: subjects, addresses and what failed."),
            new PermissionDefinition(MailPermissions.SettingsManage, "Change the tenant's mail settings, look and wordings, the suppression list, and send a test message to oneself.") { BlockedWhileActing = true },
        ],
        Subscriptions = [MailEvents.Requested],
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
        services.AddTenantDbContext<MailDb>();
        services.AddIntegrationEvents<MailDb>();
        services.Configure<MailWorkerOptions>(settings.GetSection("Worker"));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<MailQueue>();
        services.AddScoped<MailPreferences>();
        services.AddSingleton<MailDeliveryReports>();
        services.AddIntegrationHandler<MailRequestedHandler>(MailEvents.Requested);
        services.AddSingleton<MailSender>();
        services.AddHostedService(sp => sp.GetRequiredService<MailSender>());
    }
}

/// <summary>
/// Queues a <see cref="MailRequest"/> from another module. A request that is not valid is logged as dropped; when the
/// identity service can't be asked for addresses the handler fails, and the platform retries the event.
/// </summary>
public sealed class MailRequestedHandler(MailQueue queue, Microsoft.Extensions.Logging.ILogger<MailRequestedHandler> log) : IIntegrationEventHandler
{
    public async Task HandleAsync(IntegrationEnvelope envelope, CancellationToken ct)
    {
        var request = envelope.DataAs<MailRequest>();
        if (request.Problem() is { } problem)
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(log,
                "Mail request {Event} from {Source} dropped: {Problem}", envelope.Id, envelope.Source, problem);
            return;
        }
        await queue.EnqueueAsync(request, envelope.Source, ct);
    }
}
