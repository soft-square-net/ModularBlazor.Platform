namespace soft.square.net.WebApi.Identity.Server.Data;

/// <summary>
/// One email the service sends (an invitation, a password link): written in the same save as the change it reports,
/// sent by <see cref="Mail.MailOutboxSender"/> with retries. The bodies hold one-time links, so they are cleared once
/// the message is sent or given up; the row stays as a short record (to, subject, kind, when) and is deleted later.
/// </summary>
public sealed class MailOutboxMessage
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    /// <summary>What the message is: <see cref="Mail.MailKinds"/>.</summary>
    public string Kind { get; set; } = "";
    public string? UserId { get; set; }
    public string To { get; set; } = "";
    public string? ToName { get; set; }
    public string Subject { get; set; } = "";
    public string HtmlBody { get; set; } = "";
    public string TextBody { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    /// <summary>When the sender gave up (after <see cref="Mail.MailOutboxSender.MaxAttempts"/>).</summary>
    public DateTimeOffset? FailedAt { get; set; }
    public string? LastError { get; set; }
}
