using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Data;

/// <summary>A tenant row in the tenant store (schema "platform", table "tenants").</summary>
public sealed class TenantRecord
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public TenantStatus Status { get; set; } = TenantStatus.Active;
    public List<string> Hosts { get; set; } = [];
    public string DatabaseServer { get; set; } = "";
    public string DatabaseName { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The tenant seed this tenant was created from (null: created by hand or from configuration).</summary>
    public string? SeedId { get; set; }

    /// <summary>The last seed version fully reconciled into this tenant (null: not yet, or not seeded).</summary>
    public long? SeedVersion { get; set; }

    public TenantInfo ToInfo() => new(Id, Name, Status, Hosts.ToArray(), DatabaseServer, DatabaseName);
}

/// <summary>
/// A grant row (schema "platform", table "access_grants"): a permission in a scope for a user inside one tenant,
/// optionally time-windowed. Kept in the platform store, keyed by tenant, so every replica of every pool can evaluate
/// rights without the tenant's database.
/// </summary>
public sealed class AccessGrantRecord
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Permission { get; set; } = "";
    public string Scope { get; set; } = "";
    public DateTimeOffset? ValidFrom { get; set; }
    public DateTimeOffset? ValidTo { get; set; }
    public string Source { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}

/// <summary>
/// A subscription row (schema "platform", table "tenant_subscriptions"): a period [StartsAt, EndsAt) of one tenant.
/// Informational: nothing in the request path reads it; admins suspend tenants by hand.
/// </summary>
public sealed class TenantSubscriptionRecord
{
    public Guid Id { get; set; }
    public string TenantId { get; set; } = "";
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public string? Plan { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancelledBy { get; set; }
    public string? CancelReason { get; set; }

    public SubscriptionState StateAt(DateTimeOffset now) =>
        CancelledAt is not null ? SubscriptionState.Cancelled
        : now < StartsAt ? SubscriptionState.Upcoming
        : now < EndsAt ? SubscriptionState.Current
        : SubscriptionState.Ended;

    public TenantSubscription ToContract(DateTimeOffset now) =>
        new(Id, TenantId, StartsAt, EndsAt, Plan, Notes, StateAt(now), CreatedAt, CreatedBy, CancelledAt, CancelledBy, CancelReason);
}

/// <summary>
/// The tenant store: the registry of tenants (ConnectionStrings:TenantStore). Its schema belongs to the host, which
/// reads it on every replica of every pool and migrates it on startup; the tenancy core module writes to it.
/// </summary>
public sealed class TenantStoreDbContext(DbContextOptions<TenantStoreDbContext> options) : DbContext(options)
{
    public const string Schema = "platform";

    public DbSet<TenantRecord> Tenants => Set<TenantRecord>();

    public DbSet<AccessGrantRecord> AccessGrants => Set<AccessGrantRecord>();

    public DbSet<TenantSubscriptionRecord> Subscriptions => Set<TenantSubscriptionRecord>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        ModuleIsolation.ConfigureHistoryTable(optionsBuilder, Schema);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var provider = DatabaseProviderAdapter.ForEfProvider(Database.ProviderName)?.Provider ?? DatabaseProvider.PostgreSql;
        var schemas = ModuleIsolation.UsesSchemas(Database.ProviderName);
        if (schemas) modelBuilder.HasDefaultSchema(Schema);

        modelBuilder.Entity<TenantRecord>(tenant =>
        {
            tenant.ToTable("tenants");
            tenant.HasKey(t => t.Id);
            tenant.Property(t => t.Id).HasMaxLength(64);
            tenant.Property(t => t.Name).HasMaxLength(200);
            tenant.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
            tenant.Property(t => t.DatabaseServer).HasMaxLength(100);
            tenant.Property(t => t.DatabaseName).HasMaxLength(63);
            tenant.Property(t => t.SeedId).HasMaxLength(64);
            tenant.HasIndex(t => t.SeedId);

            // PostgreSQL stores host names as text[]; elsewhere one column of newline-separated names.
            if (provider != DatabaseProvider.PostgreSql)
            {
                // Oracle stores "" as NULL, which the column refuses: there, no host names are stored as one newline,
                // which reads back as none.
                var noHosts = provider == DatabaseProvider.Oracle ? "\n" : "";
                tenant.Property(t => t.Hosts)
                    .HasConversion(
                        hosts => hosts.Count == 0 ? noHosts : string.Join('\n', hosts),
                        value => value.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList(),
                        new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<string>>(
                            (a, b) => a!.SequenceEqual(b!), list => list.Aggregate(0, (h, s) => HashCode.Combine(h, s)), list => list.ToList()))
                    .HasMaxLength(2000);
            }

            // MySQL has no offset-aware type: store UTC.
            if (provider == DatabaseProvider.MySql)
            {
                tenant.Property(t => t.CreatedAt).HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
                tenant.Property(t => t.UpdatedAt).HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
            }
        });

        modelBuilder.Entity<AccessGrantRecord>(grant =>
        {
            grant.ToTable("access_grants");
            grant.HasKey(g => g.Id);
            grant.Property(g => g.TenantId).HasMaxLength(64);
            grant.Property(g => g.UserId).HasMaxLength(128);
            grant.Property(g => g.Permission).HasMaxLength(128);
            grant.Property(g => g.Scope).HasMaxLength(200);
            grant.Property(g => g.Source).HasMaxLength(100);
            grant.Property(g => g.CreatedBy).HasMaxLength(128);
            grant.HasIndex(g => new { g.TenantId, g.UserId });
            grant.HasIndex(g => new { g.TenantId, g.Source });

            if (provider == DatabaseProvider.MySql)
            {
                grant.Property(g => g.CreatedAt).HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
                grant.Property(g => g.ValidFrom).HasConversion(
                    v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                    v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : null);
                grant.Property(g => g.ValidTo).HasConversion(
                    v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                    v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : null);
            }
        });

        modelBuilder.Entity<TenantSubscriptionRecord>(subscription =>
        {
            subscription.ToTable("tenant_subscriptions");
            subscription.HasKey(s => s.Id);
            subscription.Property(s => s.TenantId).HasMaxLength(64);
            subscription.Property(s => s.Plan).HasMaxLength(100);
            subscription.Property(s => s.Notes).HasMaxLength(1000);
            subscription.Property(s => s.CreatedBy).HasMaxLength(128);
            subscription.Property(s => s.CancelledBy).HasMaxLength(128);
            subscription.Property(s => s.CancelReason).HasMaxLength(500);
            subscription.HasOne<TenantRecord>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Cascade);
            subscription.HasIndex(s => new { s.TenantId, s.StartsAt });
            subscription.HasIndex(s => s.EndsAt); // the report: what ends soon

            if (provider == DatabaseProvider.MySql)
            {
                subscription.Property(s => s.StartsAt).HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
                subscription.Property(s => s.EndsAt).HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
                subscription.Property(s => s.CreatedAt).HasConversion(v => v.UtcDateTime, v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
                subscription.Property(s => s.CancelledAt).HasConversion(
                    v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                    v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : null);
            }
        });

        if (!schemas) ModuleIsolation.PrefixTables(modelBuilder, Schema);
    }

    /// <summary>
    /// Configures the tenant store on its server's engine (DatabaseServers:TenantStore:Provider), with the per-engine
    /// migration sets of this assembly (Migrations/TenantStore/&lt;Provider&gt;).
    /// </summary>
    public static void Configure(DbContextOptionsBuilder options, DatabaseServer store)
    {
        store.Adapter.Use(options, store.ConnectionString, "");
        options.ReplaceService<Microsoft.EntityFrameworkCore.Migrations.IMigrationsAssembly, ProviderMigrationsAssembly>();
    }
}

/// <summary>Writes to the tenant store (scoped). Callers then call <see cref="ITenantDirectory.NotifyChangedAsync"/>.</summary>
public sealed class TenantRegistry(TenantStoreDbContext db)
{
    public async Task<IReadOnlyList<TenantInfo>> ListAsync(CancellationToken ct) =>
        (await db.Tenants.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct)).Select(t => t.ToInfo()).ToArray();

    /// <summary>Adds the tenant; false when one with this id exists already.</summary>
    public Task<bool> AddAsync(TenantInfo tenant, CancellationToken ct) => AddCoreAsync(tenant, null, ct);

    private async Task<bool> AddCoreAsync(TenantInfo tenant, string? seedId, CancellationToken ct)
    {
        if (await db.Tenants.AnyAsync(t => t.Id == tenant.Id, ct)) return false;
        var now = DateTimeOffset.UtcNow;
        db.Tenants.Add(new TenantRecord
        {
            Id = tenant.Id,
            Name = tenant.Name,
            Status = tenant.Status,
            Hosts = tenant.Hosts.ToList(),
            DatabaseServer = tenant.DatabaseServer,
            DatabaseName = tenant.DatabaseName,
            SeedId = seedId,
            CreatedAt = now,
            UpdatedAt = now
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == tenant.Id, ct)) return false; // another request won
            throw;
        }
        return true;
    }

    /// <summary>Changes name, hosts or status; null when the tenant does not exist. The database cannot be moved here.</summary>
    public async Task<TenantInfo?> UpdateAsync(string id, string? name, IReadOnlyList<string>? hosts, TenantStatus? status, CancellationToken ct)
    {
        var record = await db.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (record is null) return null;
        if (name is not null) record.Name = name;
        if (hosts is not null) record.Hosts = hosts.ToList();
        if (status is not null) record.Status = status.Value;
        record.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return record.ToInfo();
    }

    /// <summary>The tenant's seed binding; null when the tenant does not exist.</summary>
    public async Task<TenantSeedState?> SeedStateAsync(string id, CancellationToken ct) =>
        await db.Tenants.AsNoTracking().Where(t => t.Id == id)
            .Select(t => new TenantSeedState(t.Id, t.SeedId, t.SeedVersion))
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Adds a tenant bound to a seed, with no reconciled version yet (<see cref="MarkSeedVersionAsync"/> sets it once
    /// everything is done); false when one with this id exists already.
    /// </summary>
    public Task<bool> AddSeededAsync(TenantInfo tenant, string seedId, CancellationToken ct) => AddCoreAsync(tenant, seedId, ct);

    /// <summary>Records that <paramref name="version"/> of the tenant's seed is fully reconciled; false when the tenant does not exist.</summary>
    public async Task<bool> MarkSeedVersionAsync(string id, string seedId, long version, CancellationToken ct)
    {
        var record = await db.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (record is null) return false;
        record.SeedId = seedId;
        record.SeedVersion = version;
        await db.SaveChangesAsync(ct);
        return true;
    }
}

/// <summary>The seed binding of a tenant row (see <see cref="TenantRecord.SeedId"/>).</summary>
public sealed record TenantSeedState(string TenantId, string? SeedId, long? SeedVersion);

/// <summary>
/// For <c>dotnet ef migrations add &lt;Name&gt; --project src/WebApi/WebApi.Data --context TenantStoreDbContext
/// --output-dir Migrations/TenantStore/&lt;Provider&gt; --namespace soft.square.net.WebApi.Data.TenantStore.Migrations.&lt;Provider&gt;
/// -- --provider &lt;Provider&gt;</c>.
/// </summary>
internal sealed class TenantStoreDesignTimeFactory : IDesignTimeDbContextFactory<TenantStoreDbContext>
{
    public TenantStoreDbContext CreateDbContext(string[] args)
    {
        var options = TenantDbDesignTime.Builder<TenantStoreDbContext>(TenantDbDesignTime.ProviderFrom(args));
        return new TenantStoreDbContext(options.Options);
    }
}
