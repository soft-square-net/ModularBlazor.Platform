using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.Core.Mail;

public enum MailStatus
{
    /// <summary>Waiting for a worker (new, or after a failed attempt).</summary>
    Queued,
    Sent,
    /// <summary>Every attempt failed; <see cref="MailMessage.LastError"/> says why.</summary>
    Failed,
    /// <summary>Never sent: <see cref="MailMessage.LastError"/> holds the reason (<see cref="MailSkipReasons"/>).</summary>
    Skipped,
    /// <summary>The relay reports it reached the recipient's server (relays that report deliveries only).</summary>
    Delivered,
    /// <summary>The recipient's server refused it after it was sent; <see cref="MailMessage.LastError"/> says why.</summary>
    Bounced,
    /// <summary>The recipient marked it as spam.</summary>
    Complained,
}

/// <summary>Why a message was not sent at all (kept in <see cref="MailMessage.LastError"/>).</summary>
public static class MailSkipReasons
{
    /// <summary>The deployment has no mail server.</summary>
    public const string NoServer = "no-server";
    /// <summary>The tenant turned its mail off.</summary>
    public const string Disabled = "disabled";
    /// <summary>Not a joined member of the tenant, or without an address.</summary>
    public const string NoAddress = "no-address";
    /// <summary>A suspended member.</summary>
    public const string Suspended = "suspended";
    /// <summary>The address is on the tenant's suppression list (it bounced, or its owner complained).</summary>
    public const string Suppressed = "suppressed";
    /// <summary>The member turned this kind of mail off (<see cref="MailOptOut"/>).</summary>
    public const string OptedOut = "opted-out";
}

/// <summary>
/// One message to one member: the queue and the log at once. The bodies are kept only until the message is sent or
/// given up (they may hold links meant for one person); the row, with its subject and address, stays for the log until
/// <see cref="MailWorkerOptions.Retention"/>.
/// </summary>
public sealed class MailMessage : ITenantOwned
{
    public const int MaxKind = 64;
    public const int MaxSource = 64;
    public const int MaxUserId = 200;
    public const int MaxAddress = 320;
    public const int MaxName = 200;
    public const int MaxSubject = 200;
    public const int MaxError = 500;
    public const int MaxProviderId = 100;
    public const int MaxResponse = 200;

    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";

    /// <summary>What sort of message (<c>{module}.{what}</c>).</summary>
    public string Kind { get; set; } = "";

    /// <summary>The module that asked for it.</summary>
    public string Source { get; set; } = "";

    public string UserId { get; set; } = "";
    public string? ToAddress { get; set; }
    public string? ToName { get; set; }
    public string Subject { get; set; } = "";
    public string Language { get; set; } = "ar";
    public string? HtmlBody { get; set; }
    public string? TextBody { get; set; }
    public MailStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }

    /// <summary>A worker is sending it until then (another one leaves it alone).</summary>
    public DateTimeOffset? LockedUntil { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    /// <summary>The last failure, or the skip reason (<see cref="MailSkipReasons"/>).</summary>
    public string? LastError { get; set; }

    /// <summary>The user who caused it, when one did.</summary>
    public string? RequestedBy { get; set; }

    /// <summary>Sent whatever the member's choices (<see cref="Contracts.Mail.MailRequest.Essential"/>).</summary>
    public bool Essential { get; set; }

    /// <summary>The relay's id of the message, which its delivery events name.</summary>
    public string? ProviderId { get; set; }

    /// <summary>What the server answered when it took the message.</summary>
    public string? ServerResponse { get; set; }

    /// <summary>When the relay reported the delivery, the bounce or the complaint.</summary>
    public DateTimeOffset? ReportedAt { get; set; }

    /// <summary>Changes with every update: two workers claiming the same message, the second one fails.</summary>
    public Guid Stamp { get; set; }
}

/// <summary>A tenant's mail settings. No row: the defaults.</summary>
public sealed class MailTenantSettings : ITenantOwned
{
    public const int MaxFromName = 100;

    public string TenantId { get; set; } = "";

    /// <summary>Off: nothing is sent for the tenant (requests are logged as skipped).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The sender's name; null: the tenant's name.</summary>
    public string? FromName { get; set; }

    /// <summary>The sender's address; null, or not in the deployment's allowed domains: the deployment's own.</summary>
    public string? FromAddress { get; set; }

    public string? ReplyTo { get; set; }

    /// <summary>The language of the tenant's mail (<c>ar</c> by default): requests' text in it is used first.</summary>
    public string Language { get; set; } = "ar";

    /// <summary>The colour of the brand line and the button (<c>#rrggbb</c>); null: the platform's.</summary>
    public string? AccentColor { get; set; }

    /// <summary>Plain text at the foot of every message (an address, a line about why members get mail); null: none.</summary>
    public string? Footer { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public const int MaxFooter = 500;
}

/// <summary>
/// The tenant's wording of one kind of message in one language, over what the module that asks for it says. Both parts
/// are plain text with placeholders: <c>{subject}</c> (the module's subject), <c>{name}</c> (the member's name) and
/// <c>{tenant}</c> (the sender's name).
/// </summary>
public sealed class MailTemplate : ITenantOwned
{
    public const int MaxIntro = 2000;

    public string TenantId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Language { get; set; } = "ar";

    /// <summary>The subject line; null: the module's.</summary>
    public string? Subject { get; set; }

    /// <summary>A paragraph put before the module's text; null: none.</summary>
    public string? Intro { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>Why an address is suppressed.</summary>
public static class MailSuppressionReasons
{
    public const string Bounce = "bounce";
    public const string Complaint = "complaint";
    public const string Manual = "manual";
}

/// <summary>An address the tenant no longer sends to: it bounced for good, its owner marked mail as spam, or an admin added it.</summary>
public sealed class MailSuppression : ITenantOwned
{
    public string TenantId { get; set; } = "";

    /// <summary>Lower case.</summary>
    public string Address { get; set; } = "";

    public string Reason { get; set; } = MailSuppressionReasons.Manual;
    public string? Detail { get; set; }

    /// <summary>The message that bounced or was complained about.</summary>
    public Guid? MessageId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

/// <summary>A member's "no" to one kind of message, or to every kind that is not essential (<see cref="AllKinds"/>).</summary>
public sealed class MailOptOut : ITenantOwned
{
    public const string AllKinds = "*";

    public string TenantId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Kind { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class MailDb(DbContextOptions<MailDb> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    public const string SchemaId = "mail";

    protected override string Schema => SchemaId;
    protected override bool UsesIntegrationEvents => true;

    public DbSet<MailMessage> Messages => Set<MailMessage>();
    public DbSet<MailTenantSettings> Settings => Set<MailTenantSettings>();
    public DbSet<MailTemplate> Templates => Set<MailTemplate>();
    public DbSet<MailSuppression> Suppressions => Set<MailSuppression>();
    public DbSet<MailOptOut> OptOuts => Set<MailOptOut>();

    /// <summary>SQLite (tests) can't compare or sort DateTimeOffset: those parts run in memory there.</summary>
    internal bool IsSqlite => Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true;

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        var oracle = DatabaseProviderAdapter.ForEfProvider(Database.ProviderName)?.Provider == DatabaseProvider.Oracle;

        var message = modelBuilder.Entity<MailMessage>();
        message.ToTable("messages");
        message.HasKey(e => e.Id);
        message.Property(e => e.Kind).HasMaxLength(MailMessage.MaxKind);
        message.Property(e => e.Source).HasMaxLength(MailMessage.MaxSource);
        message.Property(e => e.UserId).HasMaxLength(MailMessage.MaxUserId);
        message.Property(e => e.ToAddress).HasMaxLength(MailMessage.MaxAddress);
        message.Property(e => e.ToName).HasMaxLength(MailMessage.MaxName);
        message.Property(e => e.Subject).HasMaxLength(MailMessage.MaxSubject);
        message.Property(e => e.Language).HasMaxLength(10);
        message.Property(e => e.Status).HasConversion<string>().HasMaxLength(16);
        message.Property(e => e.LastError).HasMaxLength(MailMessage.MaxError);
        message.Property(e => e.RequestedBy).HasMaxLength(MailMessage.MaxUserId);
        message.Property(e => e.ProviderId).HasMaxLength(MailMessage.MaxProviderId);
        message.Property(e => e.ServerResponse).HasMaxLength(MailMessage.MaxResponse);
        message.Property(e => e.Stamp).IsConcurrencyToken();
        // Unbounded text; past Oracle's NVARCHAR2 limit, so CLOBs there.
        if (oracle)
        {
            message.Property(e => e.HtmlBody).HasColumnType("NCLOB");
            message.Property(e => e.TextBody).HasColumnType("NCLOB");
        }
        message.HasIndex(e => new { e.TenantId, e.Status, e.NextAttemptAt });
        message.HasIndex(e => new { e.TenantId, e.CreatedAt });
        message.HasIndex(e => new { e.TenantId, e.UserId, e.Kind });

        var settings = modelBuilder.Entity<MailTenantSettings>();
        settings.ToTable("settings");
        settings.HasKey(e => e.TenantId);
        settings.Property(e => e.FromName).HasMaxLength(MailTenantSettings.MaxFromName);
        settings.Property(e => e.FromAddress).HasMaxLength(MailMessage.MaxAddress);
        settings.Property(e => e.ReplyTo).HasMaxLength(MailMessage.MaxAddress);
        settings.Property(e => e.Language).HasMaxLength(10);
        settings.Property(e => e.UpdatedBy).HasMaxLength(MailMessage.MaxUserId);
        settings.Property(e => e.AccentColor).HasMaxLength(7);
        settings.Property(e => e.Footer).HasMaxLength(MailTenantSettings.MaxFooter);

        var template = modelBuilder.Entity<MailTemplate>();
        template.ToTable("templates");
        template.HasKey(e => new { e.TenantId, e.Kind, e.Language });
        template.Property(e => e.Kind).HasMaxLength(MailMessage.MaxKind);
        template.Property(e => e.Language).HasMaxLength(10);
        template.Property(e => e.Subject).HasMaxLength(MailMessage.MaxSubject);
        template.Property(e => e.Intro).HasMaxLength(MailTemplate.MaxIntro);
        template.Property(e => e.UpdatedBy).HasMaxLength(MailMessage.MaxUserId);

        var suppression = modelBuilder.Entity<MailSuppression>();
        suppression.ToTable("suppressions");
        suppression.HasKey(e => new { e.TenantId, e.Address });
        suppression.Property(e => e.Address).HasMaxLength(MailMessage.MaxAddress);
        suppression.Property(e => e.Reason).HasMaxLength(16);
        suppression.Property(e => e.Detail).HasMaxLength(MailMessage.MaxError);
        suppression.Property(e => e.CreatedBy).HasMaxLength(MailMessage.MaxUserId);

        var optOut = modelBuilder.Entity<MailOptOut>();
        optOut.ToTable("opt_outs");
        optOut.HasKey(e => new { e.TenantId, e.UserId, e.Kind });
        optOut.Property(e => e.UserId).HasMaxLength(MailMessage.MaxUserId);
        optOut.Property(e => e.Kind).HasMaxLength(MailMessage.MaxKind);
    }
}

/// <summary><c>dotnet ef</c> only (see scripts/Add-Migration.ps1).</summary>
public sealed class MailDbFactory : IDesignTimeDbContextFactory<MailDb>
{
    public MailDb CreateDbContext(string[] args) => new(TenantDbDesignTime.Options<MailDb>(args), TenantDbDesignTime.Tenant);
}
