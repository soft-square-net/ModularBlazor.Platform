using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.SharedKernel;

namespace soft.square.net.WebApi.Modules.Core.Preferences;

/// <summary>One preference of one user in one tenant: a JSON value by module and key.</summary>
public sealed class UserPreference : ITenantOwned
{
    public const int MaxIssuer = 300;
    public const int MaxSubject = 200;

    public string TenantId { get; set; } = "";

    /// <summary>
    /// SHA-256 (hex) of the token's issuer and subject (<see cref="PreferenceOwner.Key"/>): with the tenant, module and key
    /// it is the primary key, which then stays under SQL Server's 900-byte key limit whatever the issuer's length.
    /// </summary>
    public string Owner { get; set; } = "";

    public string Module { get; set; } = "";
    public string Key { get; set; } = "";

    /// <summary>The token's <c>iss</c>, kept for support and for deleting a person's data.</summary>
    public string Issuer { get; set; } = "";

    /// <summary>The token's <c>sub</c>.</summary>
    public string Subject { get; set; } = "";

    /// <summary>The value as JSON text (at most <see cref="PreferenceRules.MaxValueBytes"/> bytes of UTF-8).</summary>
    public string Value { get; set; } = "";

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Whose preferences: the signed-in user, by the issuer and subject of their token.</summary>
public sealed record PreferenceOwner(string Issuer, string Subject)
{
    /// <summary>SHA-256 (lower-case hex) of "issuer\nsubject".</summary>
    public string Key { get; } = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Issuer + "\n" + Subject)));
}

public sealed class PreferencesDb(DbContextOptions<PreferencesDb> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    public const string SchemaId = "preferences";

    protected override string Schema => SchemaId;

    public DbSet<UserPreference> Values => Set<UserPreference>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        var value = modelBuilder.Entity<UserPreference>();
        value.ToTable("user_preferences");
        value.HasKey(e => new { e.TenantId, e.Owner, e.Module, e.Key });
        value.Property(e => e.Owner).HasMaxLength(64);
        value.Property(e => e.Module).HasMaxLength(PreferenceRules.MaxModuleLength);
        value.Property(e => e.Key).HasMaxLength(PreferenceRules.MaxKeyLength);
        value.Property(e => e.Issuer).HasMaxLength(UserPreference.MaxIssuer);
        value.Property(e => e.Subject).HasMaxLength(UserPreference.MaxSubject);
        // No length: unbounded text. 16 KiB of JSON is past Oracle's NVARCHAR2 limit (EF's default there), so a CLOB.
        var text = value.Property(e => e.Value).IsRequired();
        if (DatabaseProviderAdapter.ForEfProvider(Database.ProviderName)?.Provider == DatabaseProvider.Oracle) text.HasColumnType("NCLOB");
        value.HasIndex(e => new { e.TenantId, e.Owner });
    }
}

/// <summary><c>dotnet ef</c> only (see scripts/Add-Migration.ps1).</summary>
public sealed class PreferencesDbFactory : IDesignTimeDbContextFactory<PreferencesDb>
{
    public PreferencesDb CreateDbContext(string[] args) => new(TenantDbDesignTime.Options<PreferencesDb>(args), TenantDbDesignTime.Tenant);
}
