namespace soft.square.net.WebApi.Mail;

/// <summary>How SMTP connects: plain (a dev server such as Mailpit), STARTTLS, or TLS from the start (port 465).</summary>
public enum MailSecurity { Auto, None, StartTls, SslOnConnect }

/// <summary>
/// The outgoing mail server and the sender (section <c>Mail</c>). <see cref="Host"/> and <see cref="Port"/> may come
/// from <c>ConnectionStrings:mail</c> instead (<c>smtp://host:port</c>, or <c>Endpoint=smtp://host:port</c>).
/// Without a host and a from-address, mail is off: callers check <see cref="IsConfigured"/>.
/// </summary>
public sealed class MailOptions
{
    public const string Section = "Mail";

    public string? Host { get; set; }
    public int Port { get; set; } = 25;
    public MailSecurity Security { get; set; } = MailSecurity.Auto;
    /// <summary>The SMTP account; empty: no authentication. Keep the password in a secret store.</summary>
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string? FromAddress { get; set; }
    public string? FromName { get; set; }
    /// <summary>How long one send may take.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromAddress);

    /// <summary>Host and port from a connection string: <c>smtp://host:port</c>, <c>smtps://host:port</c>, or <c>Endpoint=...</c>.</summary>
    public void ApplyConnectionString(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return;
        var value = connectionString.Trim();
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.StartsWith("Endpoint=", StringComparison.OrdinalIgnoreCase)) value = part["Endpoint=".Length..];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host)) return;
        Host = uri.Host;
        if (!uri.IsDefaultPort && uri.Port > 0) Port = uri.Port;
        if (uri.Scheme.Equals("smtps", StringComparison.OrdinalIgnoreCase))
        {
            Security = MailSecurity.SslOnConnect;
            if (uri.IsDefaultPort) Port = 465;
        }
    }
}
