using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace soft.square.net.WebApi.Mail;

public static class MailServiceCollectionExtensions
{
    /// <summary>
    /// <see cref="IMailTransport"/> from the <c>Mail</c> section: SMTP, or Postmark's HTTP API (<c>Mail:Transport</c>, or
    /// <c>postmark://</c> in <c>ConnectionStrings:mail</c>, which otherwise gives the SMTP host and port). The choice is
    /// made at startup.
    /// </summary>
    public static IServiceCollection AddPlatformMail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MailOptions>()
            .Bind(configuration.GetSection(MailOptions.Section))
            .PostConfigure(o => o.ApplyConnectionString(configuration.GetConnectionString("mail")));
        services.AddSingleton<SmtpMailTransport>();
        services.AddHttpClient(PostmarkMailTransport.ClientName);
        services.AddSingleton<PostmarkMailTransport>();
        services.AddSingleton<IMailTransport>(sp =>
            sp.GetRequiredService<IOptions<MailOptions>>().Value.Transport == MailTransportKind.Postmark
                ? sp.GetRequiredService<PostmarkMailTransport>()
                : sp.GetRequiredService<SmtpMailTransport>());
        return services;
    }
}
