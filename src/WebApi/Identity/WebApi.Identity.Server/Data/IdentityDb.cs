using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace soft.square.net.WebApi.Identity.Server.Data;

/// <summary>One global account per person. Tenants are reached through <see cref="TenantMembership"/>.</summary>
public sealed class ApplicationUser : IdentityUser
{
    public string? DisplayName { get; set; }
    /// <summary>The language the user chose ("ar", "en"); null until they choose one.</summary>
    public string? Language { get; set; }
    /// <summary>Changes with every new picture (<see cref="UserAvatar"/>); null without one.</summary>
    public string? AvatarVersion { get; set; }
}

/// <summary>The account's picture, apart from the account so reading users never loads it.</summary>
public sealed class UserAvatar
{
    public string UserId { get; set; } = "";
    public byte[] Image { get; set; } = [];
}

public enum MembershipStatus { Invited = 0, Active = 1, Suspended = 2 }

/// <summary>Role of a member inside one tenant. Not a permission: grants live in the WebApi host.</summary>
public static class MembershipRoles
{
    public const string Member = "member";
    public const string Admin = "tenant-admin";
}

/// <summary>A user's membership in one tenant. A token for that tenant is issued only while it is Active.</summary>
public sealed class TenantMembership
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public MembershipStatus Status { get; set; }
    public string Role { get; set; } = MembershipRoles.Member;
    /// <summary>Global user id (sub) of whoever invited the member; null for seeded or self-service rows.</summary>
    public string? InvitedBy { get; set; }
    public DateTimeOffset InvitedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>When the invitation was accepted; null while Invited.</summary>
    public DateTimeOffset? JoinedAt { get; set; }

    public ApplicationUser? User { get; set; }
}

/// <summary>What a user looks like inside one tenant (the tenant admin sees this, not the global account).</summary>
public sealed class TenantProfile
{
    public string UserId { get; set; } = "";
    public string TenantId { get; set; } = "";
    public string? DisplayName { get; set; }
    public string? JobTitle { get; set; }
    /// <summary>The member's own phone number in this tenant.</summary>
    public string? PhoneNumber { get; set; }
    /// <summary>Whether others in the tenant may see <see cref="PhoneNumber"/>. Off until the member turns it on.</summary>
    public bool SharePhone { get; set; }
}

/// <summary>
/// The identity service's view of a tenant: its display name for the tenant picker and its security policy.
/// The tenant directory itself belongs to the WebApi host (TenantStore); ids must match it.
/// </summary>
public sealed class TenantSettings
{
    public string TenantId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    /// <summary>Tokens for this tenant are only issued to users who signed in with MFA.</summary>
    public bool RequireMfa { get; set; }
    /// <summary>Whether members may change their own display name (on unless a tenant admin turns it off).</summary>
    public bool AllowSelfNameEdit { get; set; } = true;
}

public sealed class IdentityDb(DbContextOptions<IdentityDb> options) : IdentityDbContext<ApplicationUser>(options)
{
    public const string Schema = "identity";

    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();
    public DbSet<TenantProfile> TenantProfiles => Set<TenantProfile>();
    public DbSet<TenantSettings> Tenants => Set<TenantSettings>();
    public DbSet<MailOutboxMessage> MailOutbox => Set<MailOutboxMessage>();
    public DbSet<UserAvatar> UserAvatars => Set<UserAvatar>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);
        builder.UseOpenIddict();

        builder.Entity<ApplicationUser>().Property(u => u.Language).HasMaxLength(16);

        builder.Entity<TenantMembership>(e =>
        {
            e.ToTable("TenantMemberships");
            e.HasKey(m => m.Id);
            e.HasIndex(m => new { m.UserId, m.TenantId }).IsUnique();
            e.HasIndex(m => m.TenantId);
            e.Property(m => m.TenantId).HasMaxLength(64);
            e.Property(m => m.Role).HasMaxLength(32);
            e.Property(m => m.Status).HasConversion<string>().HasMaxLength(16);
            e.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TenantProfile>(e =>
        {
            e.ToTable("TenantProfiles");
            e.HasKey(p => new { p.UserId, p.TenantId });
            e.Property(p => p.TenantId).HasMaxLength(64);
            e.Property(p => p.PhoneNumber).HasMaxLength(32);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ApplicationUser>().Property(u => u.AvatarVersion).HasMaxLength(32);
        builder.Entity<UserAvatar>(e =>
        {
            e.ToTable("UserAvatars");
            e.HasKey(a => a.UserId);
            e.HasOne<ApplicationUser>().WithOne().HasForeignKey<UserAvatar>(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<TenantSettings>(e =>
        {
            e.ToTable("Tenants");
            e.HasKey(t => t.TenantId);
            e.Property(t => t.TenantId).HasMaxLength(64);
            e.Property(t => t.DisplayName).HasMaxLength(200);
        });

        builder.Entity<MailOutboxMessage>(e =>
        {
            e.ToTable("MailOutbox");
            e.HasKey(m => m.Id);
            e.Property(m => m.Kind).HasMaxLength(32);
            e.Property(m => m.UserId).HasMaxLength(450);
            e.Property(m => m.To).HasMaxLength(256);
            e.Property(m => m.ToName).HasMaxLength(256);
            e.Property(m => m.Subject).HasMaxLength(300);
            e.Property(m => m.LastError).HasMaxLength(1000);
            e.HasIndex(m => new { m.SentAt, m.FailedAt, m.NextAttemptAt });
            e.HasIndex(m => new { m.To, m.Kind, m.CreatedAt });
        });
    }
}
