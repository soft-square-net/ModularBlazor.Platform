using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.Core.MyWork;

/// <summary>
/// What is known of one work item, from the newest event applied to it. A removed item stays as a row with
/// <see cref="RemovedAt"/> set, so an older event that arrives late cannot bring it back.
/// </summary>
public sealed class WorkItemEntry : ITenantOwned
{
    // Key lengths: (tenant 64 + these) stays under SQL Server's 900-byte and MySQL's 3072-byte key limits.
    public const int MaxName = 64;
    public const int MaxItemId = 200;
    public const int MaxAssigneeId = 200;
    public const int MaxTitle = 500;
    /// <summary>The titles by language, as JSON: within Oracle's NVARCHAR2 limit, so every engine keeps the same.</summary>
    public const int MaxTitles = 2000;
    public const int MaxState = 100;
    public const int MaxUnitId = 100;

    public string TenantId { get; set; } = "";
    public string Module { get; set; } = "";
    public string Type { get; set; } = "";
    public string ItemId { get; set; } = "";

    public string Title { get; set; } = "";

    /// <summary>The event's <see cref="WorkItemSnapshot.Titles"/> as JSON (<c>{"en":…,"ar":…}</c>); null when it had none.</summary>
    public string? Titles { get; set; }

    public string State { get; set; } = "";

    /// <summary><c>user</c>, <c>shift</c>, <c>role</c>, <c>unit</c> or <c>approvers</c>; null when unassigned (or only ever removed).</summary>
    public string? AssigneeKind { get; set; }
    public string? AssigneeId { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public string? UnitId { get; set; }

    /// <summary>For <c>approvers</c>: <see cref="Contracts.Decisions.ApproverRule.Named"/>.</summary>
    public string? ApproverNamed { get; set; }

    /// <summary>For <c>approvers</c>: the excluded users in lowercase, each between line breaks.</summary>
    public string? ApproverExcluded { get; set; }

    /// <summary>When the newest applied event happened (UTC, whole microseconds, what every engine keeps).</summary>
    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>The module's own version of the item, when its events carry one.</summary>
    public long? Sequence { get; set; }

    public DateTimeOffset? RemovedAt { get; set; }

    /// <summary>Concurrency token: two events of one item handled at once, the second fails and is retried.</summary>
    public long Revision { get; set; }
}

public sealed class MyWorkDb(DbContextOptions<MyWorkDb> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    public const string SchemaId = "mywork";

    protected override string Schema => SchemaId;
    protected override bool UsesIntegrationEvents => true;

    public DbSet<WorkItemEntry> Items => Set<WorkItemEntry>();

    public DbSet<WorkItemApproverScope> ApproverScopes => Set<WorkItemApproverScope>();

    public DbSet<WorkItemAlert> Alerts => Set<WorkItemAlert>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        var item = modelBuilder.Entity<WorkItemEntry>();
        item.ToTable("work_items");
        item.HasKey(e => new { e.TenantId, e.Module, e.Type, e.ItemId });
        item.Property(e => e.Module).HasMaxLength(WorkItemEntry.MaxName);
        item.Property(e => e.Type).HasMaxLength(WorkItemEntry.MaxName);
        item.Property(e => e.ItemId).HasMaxLength(WorkItemEntry.MaxItemId);
        item.Property(e => e.Title).HasMaxLength(WorkItemEntry.MaxTitle);
        item.Property(e => e.Titles).HasMaxLength(WorkItemEntry.MaxTitles);
        item.Property(e => e.State).HasMaxLength(WorkItemEntry.MaxState);
        item.Property(e => e.AssigneeKind).HasMaxLength(16);
        item.Property(e => e.AssigneeId).HasMaxLength(WorkItemEntry.MaxAssigneeId);
        item.Property(e => e.UnitId).HasMaxLength(WorkItemEntry.MaxUnitId);
        item.Property(e => e.Revision).IsConcurrencyToken();
        item.HasIndex(e => new { e.TenantId, e.AssigneeKind, e.AssigneeId });
        item.Property(e => e.ApproverNamed).HasMaxLength(WorkItemEntry.MaxAssigneeId);
        item.Property(e => e.ApproverExcluded).HasMaxLength(WorkItemEntry.MaxTitles);

        // A key of its own: with the item's columns, a scope would pass SQL Server's 900-byte key limit.
        var scope = modelBuilder.Entity<WorkItemApproverScope>();
        scope.ToTable("work_item_approver_scopes");
        scope.HasKey(e => e.Id);
        scope.Property(e => e.Id).ValueGeneratedNever();
        scope.Property(e => e.Module).HasMaxLength(WorkItemEntry.MaxName);
        scope.Property(e => e.Type).HasMaxLength(WorkItemEntry.MaxName);
        scope.Property(e => e.ItemId).HasMaxLength(WorkItemEntry.MaxItemId);
        scope.Property(e => e.Scope).HasMaxLength(ApproverRule.MaxText);
        scope.HasIndex(e => new { e.TenantId, e.Module, e.Type, e.ItemId });

        var alert = modelBuilder.Entity<WorkItemAlert>();
        alert.ToTable("work_item_alerts");
        alert.HasKey(e => e.Id);
        alert.Property(e => e.Id).ValueGeneratedNever();
        alert.Property(e => e.Module).HasMaxLength(WorkItemEntry.MaxName);
        alert.Property(e => e.Type).HasMaxLength(WorkItemEntry.MaxName);
        alert.Property(e => e.ItemId).HasMaxLength(WorkItemEntry.MaxItemId);
        alert.Property(e => e.UserId).HasMaxLength(WorkItemEntry.MaxAssigneeId);
        alert.HasIndex(e => new { e.TenantId, e.Module, e.Type, e.ItemId });
    }
}

/// <summary><c>dotnet ef</c> only (see scripts/Add-Migration.ps1).</summary>
public sealed class MyWorkDbFactory : IDesignTimeDbContextFactory<MyWorkDb>
{
    public MyWorkDb CreateDbContext(string[] args) => new(TenantDbDesignTime.Options<MyWorkDb>(args), TenantDbDesignTime.Tenant);
}
