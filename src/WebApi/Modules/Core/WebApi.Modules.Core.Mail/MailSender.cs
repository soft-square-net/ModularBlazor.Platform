using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Mail;

namespace soft.square.net.WebApi.Modules.Core.Mail;

/// <summary>The workers' timing (module settings <c>Worker:*</c>).</summary>
public sealed class MailWorkerOptions
{
    /// <summary>How often each replica looks for due messages.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>The most messages one replica sends for one tenant per round.</summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>Attempts before a message is given up (30 s after the first failure, doubling, at most an hour apart).</summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>How long a claimed message is left to its worker before another one may take it.</summary>
    public TimeSpan Lock { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>How long the log keeps a message.</summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(90);
}

/// <summary>
/// Sends the queued messages of every active tenant (a hosted service of the module, on every replica that loads it).
/// Each replica claims a message before it sends it (<see cref="MailMessage.LockedUntil"/>, guarded by
/// <see cref="MailMessage.Stamp"/>), so replicas share the work and a message goes out once; one that a crashed replica
/// held goes out after its lock ends. A failure is retried later, up to <see cref="MailWorkerOptions.MaxAttempts"/>.
/// </summary>
public sealed class MailSender(IServiceProvider services, ITenantDirectory directory, IMailTransport transport, IOptionsMonitor<MailOptions> mail,
    IOptions<MailWorkerOptions> options, TimeProvider time, ILogger<MailSender> log) : BackgroundService
{
    private DateTimeOffset _lastCleanup = DateTimeOffset.MinValue;
    private MailWorkerOptions Options => options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Options.Interval, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var cleanup = time.GetUtcNow() - _lastCleanup > TimeSpan.FromHours(1);
                foreach (var tenant in directory.All.Where(t => t.IsActive))
                {
                    try
                    {
                        if (transport.IsConfigured) await SendDueAsync(tenant, stoppingToken);
                        if (cleanup) await CleanupAsync(tenant, stoppingToken);
                    }
                    catch (Exception e) when (e is not OperationCanceledException)
                    {
                        // Typically: the tenant's migration has not created the tables yet.
                        log.LogDebug(e, "Mail round for tenant {Tenant} failed", tenant.Id);
                    }
                }
                if (cleanup) _lastCleanup = time.GetUtcNow();
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Sends the tenant's due messages (at most a batch); returns how many went out.</summary>
    public async Task<int> SendDueAsync(TenantInfo tenant, CancellationToken ct)
    {
        await using var scope = services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<MailDb>();
        var now = time.GetUtcNow();

        var queued = db.Messages.Where(m => m.Status == MailStatus.Queued);
        List<MailMessage> due;
        if (db.IsSqlite)
            due = (await queued.ToListAsync(ct)).Where(m => IsDue(m, now)).OrderBy(m => m.NextAttemptAt).Take(Options.BatchSize).ToList();
        else
            due = await queued.Where(m => m.NextAttemptAt <= now && (m.LockedUntil == null || m.LockedUntil < now))
                .OrderBy(m => m.NextAttemptAt).Take(Options.BatchSize).ToListAsync(ct);
        if (due.Count == 0) return 0;

        var settings = await db.Settings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new MailTenantSettings { TenantId = tenant.Id };
        var o = mail.CurrentValue;
        var fromName = string.IsNullOrWhiteSpace(settings.FromName) ? tenant.Name : settings.FromName;
        var fromAddress = o.MaySendFrom(settings.FromAddress) ? settings.FromAddress : null;

        // An address suppressed since the message was queued (a bounce, a complaint) gets nothing.
        var suppressed = await MailQueue.SuppressedAsync(db, due.Select(m => m.ToAddress), ct);

        var sent = 0;
        foreach (var message in due)
        {
            if (!await ClaimAsync(db, message, now, ct)) continue;
            if (message.ToAddress is { } to && suppressed.Contains(to.ToLowerInvariant()))
            {
                message.Status = MailStatus.Skipped;
                message.LastError = MailSkipReasons.Suppressed;
                Clear(message);
            }
            else
            {
                try
                {
                    var result = await transport.SendAsync(new OutgoingMail(message.ToAddress!, message.Subject, message.HtmlBody ?? "", message.TextBody ?? "", message.ToName)
                    {
                        FromName = fromName,
                        FromAddress = fromAddress,
                        ReplyTo = string.IsNullOrWhiteSpace(settings.ReplyTo) ? null : settings.ReplyTo,
                        Kind = message.Kind,
                        Metadata = new Dictionary<string, string> { [MailMetadata.Tenant] = tenant.Id, [MailMetadata.Message] = message.Id.ToString() },
                    }, ct);
                    message.Status = MailStatus.Sent;
                    message.SentAt = time.GetUtcNow();
                    message.LastError = null;
                    message.ProviderId = result.ProviderMessageId is { } id ? Cut(id, MailMessage.MaxProviderId) : null;
                    message.ServerResponse = result.Response is { } response ? Cut(response.Trim(), MailMessage.MaxResponse) : null;
                    Clear(message);
                    sent++;
                }
                catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    message.Attempts++;
                    message.LastError = Cut($"{e.GetType().Name}: {e.Message}", MailMessage.MaxError);
                    if (message.Attempts >= Options.MaxAttempts || e is MailRelayException { Permanent: true })
                    {
                        message.Status = MailStatus.Failed;
                        Clear(message);
                        log.LogWarning("Mail {Id} to {To} for tenant {Tenant} failed {Attempts} times and is given up: {Error}",
                            message.Id, message.ToAddress, tenant.Id, message.Attempts, e.Message);
                    }
                    else
                    {
                        message.NextAttemptAt = time.GetUtcNow() + Backoff(message.Attempts);
                        log.LogInformation("Mail {Id} for tenant {Tenant} failed (attempt {Attempts}); retried later: {Error}",
                            message.Id, tenant.Id, message.Attempts, e.Message);
                    }
                }
            }
            message.LockedUntil = null;
            message.Stamp = Guid.NewGuid();
            await db.SaveChangesAsync(CancellationToken.None); // the outcome is kept even when the host stops now
        }
        return sent;
    }

    /// <summary>Deletes the tenant's log rows past <see cref="MailWorkerOptions.Retention"/>.</summary>
    public async Task<int> CleanupAsync(TenantInfo tenant, CancellationToken ct)
    {
        await using var scope = services.CreateTenantScope(tenant);
        var db = scope.ServiceProvider.GetRequiredService<MailDb>();
        if (db.IsSqlite) return 0;
        var before = time.GetUtcNow() - Options.Retention;
        return await db.Messages.Where(m => m.CreatedAt < before && m.Status != MailStatus.Queued).ExecuteDeleteAsync(ct);
    }

    /// <summary>30 s, 1 min, 2 min, ... at most an hour.</summary>
    public static TimeSpan Backoff(int attempts) =>
        TimeSpan.FromSeconds(Math.Min(3600, 30 * Math.Pow(2, Math.Max(0, attempts - 1))));

    private static bool IsDue(MailMessage m, DateTimeOffset now) => m.NextAttemptAt <= now && (m.LockedUntil is null || m.LockedUntil < now);

    /// <summary>Marks the message as this worker's; false when another worker changed it first.</summary>
    private async Task<bool> ClaimAsync(MailDb db, MailMessage message, DateTimeOffset now, CancellationToken ct)
    {
        message.LockedUntil = now + Options.Lock;
        message.Stamp = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(message).State = EntityState.Detached;
            return false;
        }
    }

    private static void Clear(MailMessage message)
    {
        message.HtmlBody = null;
        message.TextBody = null;
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
