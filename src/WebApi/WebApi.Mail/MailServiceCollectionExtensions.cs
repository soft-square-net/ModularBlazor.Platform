using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace soft.square.net.WebApi.Mail;

public static class MailServiceCollectionExtensions
{
    /// <summary>
    /// <see cref="IMailTransport"/> over SMTP, from the <c>Mail</c> section; <c>ConnectionStrings:mail</c>, when set,
    /// gives the host and port.
    /// </summary>
    public static IServiceCollection AddPlatformMail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MailOptions>()
            .Bind(configuration.GetSection(MailOptions.Section))
            .PostConfigure(o => o.ApplyConnectionString(configuration.GetConnectionString("mail")));
        services.AddSingleton<IMailTransport, SmtpMailTransport>();
        return services;
    }
}
