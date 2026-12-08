using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Identity.Server.Data;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Identity.Server.Mail;

/// <summary>
/// Sends the outbox: every few seconds, the messages that are due, oldest first. A failed send is retried with a growing
/// delay (30 s, 1 min, 2 min, ... up to an hour) and given up after <see cref="MaxAttempts"/>. Several replicas share
/// the outbox: each takes its rows with <c>FOR UPDATE SKIP LOCKED</c>, so no message goes out twice. Bodies (one-time
/// links) are cleared once a message is sent or given up; the short records are deleted after <see cref="Keep"/>.
/// </summary>
public sealed class MailOutboxSender(IServiceScopeFactory scopes, IMailTransport transport, TimeProvider time, ILogger<MailOutboxSender> logger)
    : BackgroundService
{
    public const int MaxAttempts = 10;
    private const int Batch = 20;
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Keep = TimeSpan.FromDays(30);
    private DateTimeOffset _nextCleanup;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (transport.IsConfigured)
                    while (await SendDueAsync(stoppingToken) == Batch) { }
                await CleanupAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning(e, "The mail outbox could not be processed; trying again shortly."); }
            try { await Task.Delay(Poll, time, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Sends up to one batch of due messages; returns how many it took.</summary>
    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var now = time.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var due = db.Database.IsNpgsql()
            ? await db.MailOutbox.FromSql($"""
                SELECT * FROM identity."MailOutbox"
                WHERE "SentAt" IS NULL AND "FailedAt" IS NULL AND "NextAttemptAt" <= {now}
                ORDER BY "CreatedAt" LIMIT {Batch} FOR UPDATE SKIP LOCKED
                """).ToListAsync(ct)
            // Other providers (SQLite in tests) compare DateTimeOffset values in memory.
            : (await db.MailOutbox.Where(m => m.SentAt == null && m.FailedAt == null).ToListAsync(ct))
                .Where(m => m.NextAttemptAt <= now).OrderBy(m => m.CreatedAt).Take(Batch).ToList();

        foreach (var message in due)
        {
            try
            {
                await transport.SendAsync(new OutgoingMail(message.To, message.Subject, message.HtmlBody, message.TextBody, message.ToName), ct);
                message.SentAt = time.GetUtcNow();
                message.LastError = null;
                Clear(message);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                message.Attempts++;
                message.LastError = e.Message.Length > 1000 ? e.Message[..1000] : e.Message;
                if (message.Attempts >= MaxAttempts)
                {
                    message.FailedAt = time.GetUtcNow();
                    Clear(message);
                    logger.LogError("Gave up sending '{Kind}' mail to {To} after {Attempts} attempts: {Error}", message.Kind, message.To, message.Attempts, message.LastError);
                }
                else
                {
                    var delay = TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, message.Attempts - 1)));
                    message.NextAttemptAt = time.GetUtcNow() + delay;
                    logger.LogWarning("Sending '{Kind}' mail to {To} failed (attempt {Attempts}); retrying in {Delay}: {Error}",
                        message.Kind, message.To, message.Attempts, delay, message.LastError);
                }
            }
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return due.Count;
    }

    private async Task CleanupAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        if (now < _nextCleanup) return;
        _nextCleanup = now + TimeSpan.FromHours(1);
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDb>();
        var before = now - Keep;
        if (!db.Database.IsNpgsql()) return;
        await db.MailOutbox.Where(m => (m.SentAt != null && m.SentAt < before) || (m.FailedAt != null && m.FailedAt < before)).ExecuteDeleteAsync(ct);
    }

    private static void Clear(MailOutboxMessage message)
    {
        message.HtmlBody = "";
        message.TextBody = "";
    }
}

public static class IdentityMailRegistration
{
    /// <summary>
    /// The identity service's email: the SMTP transport (section <c>Mail</c>, <c>ConnectionStrings:mail</c>), the
    /// emails (<see cref="IdentityMail"/>) and the outbox sender. Without a configured server nothing is sent and the
    /// admin pages keep showing the links to pass on.
    /// </summary>
    public static IServiceCollection AddIdentityMail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddPlatformMail(configuration);
        services.AddScoped<IdentityMail>();
        services.AddHostedService<MailOutboxSender>();
        return services;
    }
}
