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

    public DateTimeOffset UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

public sealed class MailDb(DbContextOptions<MailDb> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    public const string SchemaId = "mail";

    protected override string Schema => SchemaId;
    protected override bool UsesIntegrationEvents => true;

    public DbSet<MailMessage> Messages => Set<MailMessage>();
    public DbSet<MailTenantSettings> Settings => Set<MailTenantSettings>();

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
        message.Property(e => e.Stamp).IsConcurrencyToken();
        // Unbounded text; past Oracle's NVARCHAR2 limit, so CLOBs there.
        if (oracle)
        {
            message.Property(e => e.HtmlBody).HasColumnType("NCLOB");
            message.Property(e => e.TextBody).HasColumnType("NCLOB");
        }
        message.HasIndex(e => new { e.TenantId, e.Status, e.NextAttemptAt });
        message.HasIndex(e => new { e.TenantId, e.CreatedAt });

        var settings = modelBuilder.Entity<MailTenantSettings>();
        settings.ToTable("settings");
        settings.HasKey(e => e.TenantId);
        settings.Property(e => e.FromName).HasMaxLength(MailTenantSettings.MaxFromName);
        settings.Property(e => e.FromAddress).HasMaxLength(MailMessage.MaxAddress);
        settings.Property(e => e.ReplyTo).HasMaxLength(MailMessage.MaxAddress);
        settings.Property(e => e.Language).HasMaxLength(10);
        settings.Property(e => e.UpdatedBy).HasMaxLength(MailMessage.MaxUserId);
    }
}

/// <summary><c>dotnet ef</c> only (see scripts/Add-Migration.ps1).</summary>
public sealed class MailDbFactory : IDesignTimeDbContextFactory<MailDb>
{
    public MailDb CreateDbContext(string[] args) => new(TenantDbDesignTime.Options<MailDb>(args), TenantDbDesignTime.Tenant);
}
