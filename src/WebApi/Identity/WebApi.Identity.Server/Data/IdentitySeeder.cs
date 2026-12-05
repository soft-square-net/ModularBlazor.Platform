using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using soft.square.net.WebApi.Identity.Server.Admin;
using soft.square.net.WebApi.Identity.Server.Auth;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace soft.square.net.WebApi.Identity.Server.Data;

public sealed class IdentityServerOptions
{
    /// <summary>The issuer (the service's public URL). Null: OpenIddict uses the request's base URL.</summary>
    public Uri? Issuer { get; set; }
    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(14);

    public static readonly TimeSpan DefaultSetPasswordLinkLifetime = TimeSpan.FromDays(3);

    /// <summary>How long a set-password link works (Identity:SetPasswordLinkLifetime, e.g. "3.00:00:00").</summary>
    public TimeSpan SetPasswordLinkLifetime { get; set; } = DefaultSetPasswordLinkLifetime;

    public BlazorClientOptions BlazorClient { get; set; } = new();
    /// <summary>
    /// Elsa Studio's own sign-in (a public client). Registered only when it has redirect URIs: a deployment that hosts
    /// no Studio has no such client.
    /// </summary>
    public BlazorClientOptions ElsaStudioClient { get; set; } = new() { ClientId = "elsa-studio" };
    /// <summary>
    /// Elsa Studio opened to look at a run (scope <c>elsa.view</c>, never <c>api</c>). Registered only when it has
    /// redirect URIs, like <see cref="ElsaStudioClient"/>.
    /// </summary>
    public BlazorClientOptions ElsaViewerClient { get; set; } = new() { ClientId = "elsa-viewer" };
    public ServiceClientOptions ElsaClient { get; set; } = new();
    /// <summary>The WebApi's identity-admin module: the only caller of the service admin API (scope identity.admin).</summary>
    public ServiceClientOptions AdminClient { get; set; } = new() { ClientId = "webapi-identity-admin" };
    /// <summary>
    /// The WebApi's impersonation module: the only caller of the ticket API (scope identity.impersonate). Not registered
    /// without a secret.
    /// </summary>
    public ServiceClientOptions ImpersonationClient { get; set; } = new() { ClientId = "webapi-impersonation" };
    /// <summary>
    /// The WebApi host's members client: the only caller of the member search with email addresses (scope
    /// identity.members). The host uses it only for callers it has checked for <c>users.email.read</c>. Not registered
    /// without a secret: the host then searches with the caller's own token, names only.
    /// </summary>
    public ServiceClientOptions MembersClient { get; set; } = new() { ClientId = "webapi-members" };
    /// <summary>
    /// Further service clients of the WebApi (client credentials, scope <c>api</c>): one for each connector or service
    /// that calls it, so that none signs in as another, such as <c>elsa-workflows</c>, and holds its rights. Registering
    /// a client grants it nothing: what it may do is each tenant's grants, and what a module's settings trust it with.
    /// An entry without a secret is not registered.
    /// </summary>
    public List<ExtraServiceClientOptions> ServiceClients { get; set; } = [];
    public SeedOptions Seed { get; set; } = new();
}

public sealed class BlazorClientOptions
{
    public string ClientId { get; set; } = "blazor-client";
    public List<string> RedirectUris { get; set; } = [];
    public List<string> PostLogoutRedirectUris { get; set; } = [];
}

public sealed class ServiceClientOptions
{
    public string ClientId { get; set; } = "elsa-workflows";
    /// <summary>Development value in appsettings.Development.json; production from a secret store.</summary>
    public string? ClientSecret { get; set; }
}

/// <summary>One entry of <c>Identity:ServiceClients</c>. It has no default id: each entry names its own client.</summary>
public sealed class ExtraServiceClientOptions
{
    public string ClientId { get; set; } = "";
    /// <summary>From a secret store; a Development value only in a Development setup.</summary>
    public string? ClientSecret { get; set; }
    public string? DisplayName { get; set; }
}

public sealed class SeedOptions
{
    public List<TenantSeed> Tenants { get; set; } = [];
    public List<UserSeed> Users { get; set; } = [];
}

public sealed class TenantSeed
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public bool RequireMfa { get; set; }
}

public sealed class UserSeed
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string? DisplayName { get; set; }
    public List<string> PlatformRoles { get; set; } = [];
    public List<MembershipSeed> Memberships { get; set; } = [];
}

public sealed class MembershipSeed
{
    public string Tenant { get; set; } = "";
    public string Role { get; set; } = MembershipRoles.Member;
    public string? DisplayName { get; set; }
}

/// <summary>Migrates the database, registers the clients and scopes, and seeds the development data.</summary>
public static class IdentitySeeder
{
    public static async Task InitializeAsync(IServiceProvider root, CancellationToken ct = default)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var options = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<IdentityServerOptions>>().Value;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IdentitySeeder));

        // EF Core 9+ takes a database lock around migrations, so concurrent replicas are safe.
        await services.GetRequiredService<IdentityDb>().Database.MigrateAsync(ct);

        await EnsureScopesAsync(services.GetRequiredService<IOpenIddictScopeManager>(), ct);
        await EnsureClientsAsync(services.GetRequiredService<IOpenIddictApplicationManager>(), options, logger, ct);
        await SeedDataAsync(services, options.Seed, logger, ct);
    }

    /// <summary>
    /// Elsa Studio signs the user in by itself, for the tenant it asks for: the same user, scope and tenant checks as the
    /// Blazor client's. Less than that client gets: no refresh token and no revocation; a new access token comes from the
    /// identity service's own sign-in cookie.
    /// </summary>
    private static async Task EnsureElsaStudioClientAsync(
        IOpenIddictApplicationManager applications, BlazorClientOptions options, string displayName, ILogger logger,
        CancellationToken ct)
    {
        if (options.RedirectUris.Count == 0) return;
        var studio = new OpenIddictApplicationDescriptor
        {
            ClientId = options.ClientId,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Implicit,
            DisplayName = displayName,
            Permissions =
            {
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.EndSession,
                Permissions.GrantTypes.AuthorizationCode, Permissions.ResponseTypes.Code,
                Permissions.Scopes.Profile, Permissions.Scopes.Email, Permissions.Prefixes.Scope + IdentityClaims.ApiScope,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        foreach (var uri in options.RedirectUris) studio.RedirectUris.Add(new Uri(uri));
        foreach (var uri in options.PostLogoutRedirectUris) studio.PostLogoutRedirectUris.Add(new Uri(uri));
        await UpsertAsync(applications, studio, ct, logger);
    }

    private static async Task EnsureScopesAsync(IOpenIddictScopeManager scopes, CancellationToken ct)
    {
        var descriptor = new OpenIddictScopeDescriptor
        {
            Name = IdentityClaims.ApiScope,
            DisplayName = "Modular WebApi",
            Resources = { IdentityClaims.Audience },
        };
        if (await scopes.FindByNameAsync(descriptor.Name, ct) is { } existing) await scopes.UpdateAsync(existing, descriptor, ct);
        else await scopes.CreateAsync(descriptor, ct);

        // The Elsa run viewer's scope: its own audience, which the WebApi accepts on Elsa's API only.
        var viewer = new OpenIddictScopeDescriptor
        {
            Name = IdentityClaims.ElsaViewScope,
            DisplayName = "Look at a workflow run",
            Resources = { IdentityClaims.ElsaViewerAudience },
        };
        if (await scopes.FindByNameAsync(viewer.Name, ct) is { } existingViewer) await scopes.UpdateAsync(existingViewer, viewer, ct);
        else await scopes.CreateAsync(viewer, ct);

        // The service admin API: a token for this service itself (audience modular-identity), not for the WebApi.
        var admin = new OpenIddictScopeDescriptor
        {
            Name = IdentityClaims.AdminScope,
            DisplayName = "Identity service administration",
            Resources = { IdentityClaims.IdentityAudience },
        };
        if (await scopes.FindByNameAsync(admin.Name, ct) is { } existingAdmin) await scopes.UpdateAsync(existingAdmin, admin, ct);
        else await scopes.CreateAsync(admin, ct);

        // The impersonation module's tickets: like the admin scope, a token for this service alone.
        var impersonate = new OpenIddictScopeDescriptor
        {
            Name = ImpersonationNames.Scope,
            DisplayName = "Impersonation tickets",
            Resources = { IdentityClaims.IdentityAudience },
        };
        if (await scopes.FindByNameAsync(impersonate.Name, ct) is { } existingImpersonate) await scopes.UpdateAsync(existingImpersonate, impersonate, ct);
        else await scopes.CreateAsync(impersonate, ct);

        // The WebApi host's member search with email addresses: a token for this service alone, too.
        var members = new OpenIddictScopeDescriptor
        {
            Name = IdentityClaims.MembersScope,
            DisplayName = "Member search with email addresses",
            Resources = { IdentityClaims.IdentityAudience },
        };
        if (await scopes.FindByNameAsync(members.Name, ct) is { } existingMembers) await scopes.UpdateAsync(existingMembers, members, ct);
        else await scopes.CreateAsync(members, ct);
    }

    internal static async Task EnsureClientsAsync(IOpenIddictApplicationManager applications, IdentityServerOptions options, ILogger logger, CancellationToken ct)
    {
        CheckServiceClients(options); // before anything is written: a wrong list changes no client

        // Public SPA client: Authorization Code + PKCE, refresh tokens, no secret.
        var blazor = new OpenIddictApplicationDescriptor
        {
            ClientId = options.BlazorClient.ClientId,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Implicit,
            DisplayName = "Modular Blazor",
            Permissions =
            {
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.EndSession,
                Permissions.Endpoints.Revocation,
                Permissions.GrantTypes.AuthorizationCode, Permissions.GrantTypes.RefreshToken,
                // Acting as another member: the person's own token plus a ticket (Auth/Impersonation.cs).
                Permissions.GrantTypes.TokenExchange,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Profile, Permissions.Scopes.Email, Permissions.Prefixes.Scope + IdentityClaims.ApiScope,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        foreach (var uri in options.BlazorClient.RedirectUris) blazor.RedirectUris.Add(new Uri(uri));
        foreach (var uri in options.BlazorClient.PostLogoutRedirectUris) blazor.PostLogoutRedirectUris.Add(new Uri(uri));
        await UpsertAsync(applications, blazor, ct, logger);

        await EnsureStudioClientAsync(applications, options.ElsaStudioClient, "Elsa Studio", IdentityClaims.ApiScope, logger, ct);
        await EnsureStudioClientAsync(applications, options.ElsaViewerClient, "Elsa run viewer", IdentityClaims.ElsaViewScope, logger, ct);

        // The WebApi's identity-admin module: client credentials, the service admin scope only. Not registered without
        // a secret (Development: appsettings.Development.json; elsewhere a secret store).
        if (string.IsNullOrEmpty(options.AdminClient.ClientSecret))
            logger.LogWarning("Identity:AdminClient:ClientSecret is not set; the {Client} client is not registered.", options.AdminClient.ClientId);
        else
            await UpsertAsync(applications, new OpenIddictApplicationDescriptor
            {
                ClientId = options.AdminClient.ClientId,
                ClientSecret = options.AdminClient.ClientSecret,
                ClientType = ClientTypes.Confidential,
                DisplayName = "WebApi identity admin",
                Permissions =
                {
                    Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
                    Permissions.Prefixes.Scope + IdentityClaims.AdminScope,
                },
            }, ct, logger);

        // The WebApi's impersonation module: client credentials, the ticket scope only. Not registered without a secret.
        if (string.IsNullOrEmpty(options.ImpersonationClient.ClientSecret))
            logger.LogInformation("Identity:ImpersonationClient:ClientSecret is not set; the {Client} client is not registered (no impersonation).",
                options.ImpersonationClient.ClientId);
        else
            await UpsertAsync(applications, new OpenIddictApplicationDescriptor
            {
                ClientId = options.ImpersonationClient.ClientId,
                ClientSecret = options.ImpersonationClient.ClientSecret,
                ClientType = ClientTypes.Confidential,
                DisplayName = "WebApi impersonation",
                Permissions =
                {
                    Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
                    Permissions.Prefixes.Scope + ImpersonationNames.Scope,
                },
            }, ct, logger);

        // The WebApi host's members client: client credentials, the members scope only. Not registered without a secret.
        if (string.IsNullOrEmpty(options.MembersClient.ClientSecret))
            logger.LogInformation("Identity:MembersClient:ClientSecret is not set; the {Client} client is not registered (member search shows no email addresses).",
                options.MembersClient.ClientId);
        else
            await UpsertAsync(applications, new OpenIddictApplicationDescriptor
            {
                ClientId = options.MembersClient.ClientId,
                ClientSecret = options.MembersClient.ClientSecret,
                ClientType = ClientTypes.Confidential,
                DisplayName = "WebApi member search",
                Permissions =
                {
                    Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
                    Permissions.Prefixes.Scope + IdentityClaims.MembersScope,
                },
            }, ct, logger);

        await EnsureServiceClientsAsync(applications, options, logger, ct);

        // Confidential service client: client credentials only.
        if (string.IsNullOrEmpty(options.ElsaClient.ClientSecret))
        {
            logger.LogWarning("Identity:ElsaClient:ClientSecret is not set; the {Client} client is not registered.", options.ElsaClient.ClientId);
            return;
        }
        var elsa = new OpenIddictApplicationDescriptor
        {
            ClientId = options.ElsaClient.ClientId,
            ClientSecret = options.ElsaClient.ClientSecret,
            ClientType = ClientTypes.Confidential,
            DisplayName = "Elsa Workflows",
            Permissions =
            {
                Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
                Permissions.Prefixes.Scope + IdentityClaims.ApiScope,
            },
        };
        await UpsertAsync(applications, elsa, ct, logger);

    /*───────────────────────Ahmed_Galal───────────────────────────*/
    var scalar = new OpenIddictApplicationDescriptor
    {
      ClientId = ScalarClientId,
      ClientType = ClientTypes.Public,
      ConsentType = ConsentTypes.Implicit,
      DisplayName = "Scalar API Documentation",

      Permissions =
    {
        Permissions.Endpoints.Authorization,
        Permissions.Endpoints.Token,

        Permissions.GrantTypes.AuthorizationCode,
        Permissions.GrantTypes.RefreshToken,

        Permissions.ResponseTypes.Code,

        Permissions.Scopes.Profile,
        Permissions.Scopes.Email,
        Permissions.Prefixes.Scope + IdentityClaims.ApiScope,
        Permissions.Prefixes.Scope + Scopes.OfflineAccess
    },

      Requirements =
    {
        Requirements.Features.ProofKeyForCodeExchange
    }
    };

    // Register the actual Scalar redirect URI here.
    scalar.RedirectUris.Add(
        new Uri("http://localhost:5080/scalar/"));
    scalar.RedirectUris.Add(new Uri("http://localhost:5080/pools/core/scalar/"));
    scalar.RedirectUris.Add(new Uri("http://localhost:5080/pools/sales/scalar/"));
    scalar.RedirectUris.Add(new Uri("http://localhost:5080/pools/worker/scalar/"));

    await UpsertAsync(applications, scalar, ct);
    /*───────────────────────Ahmed_Galal───────────────────────────*/
  }

    private const string ScalarClientId = "scalar-client";

    /// <summary>
    /// Refuses a wrong <c>Identity:ServiceClients</c> list: an entry must not replace a built-in client (the Blazor
    /// client would become a service's, say) or another entry, and its id is a client id as the admin UI takes one. A
    /// GUID is refused too: it is the form of a user id, and a client's token would then use that user's grants.
    /// </summary>
    private static void CheckServiceClients(IdentityServerOptions options)
    {
        var builtIn = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            options.BlazorClient.ClientId, options.ElsaStudioClient.ClientId, options.ElsaViewerClient.ClientId,
            options.ElsaClient.ClientId, options.AdminClient.ClientId, options.ImpersonationClient.ClientId, options.MembersClient.ClientId, ScalarClientId,
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < options.ServiceClients.Count; i++)
        {
            var id = options.ServiceClients[i].ClientId;
            var problem =
                !PlatformAdmin.ClientIdPattern().IsMatch(id) || Guid.TryParse(id, out _)
                    ? "a client id is 3 to 64 characters (lower-case letters, digits, '.', '_' and '-') and not a GUID"
                    : builtIn.Contains(id) ? $"'{id}' is a built-in client"
                    : !seen.Add(id) ? $"'{id}' is listed twice"
                    : null;
            if (problem is not null) throw new InvalidOperationException($"Identity:ServiceClients:{i}:ClientId: {problem}.");
        }
    }

    /// <summary>
    /// The clients of <c>Identity:ServiceClients</c>: client credentials and the <c>api</c> scope, nothing else. A client
    /// made in the admin UI with the same id is left as it is: configuration never takes it over.
    /// </summary>
    private static async Task EnsureServiceClientsAsync(IOpenIddictApplicationManager applications, IdentityServerOptions options,
        ILogger logger, CancellationToken ct)
    {
        var manager = (RotatingApplicationManager)applications;
        foreach (var client in options.ServiceClients)
        {
            if (string.IsNullOrEmpty(client.ClientSecret))
            {
                logger.LogWarning("Identity:ServiceClients has no secret for {Client}; it is not registered.", client.ClientId);
                continue;
            }
            if (await manager.FindByClientIdAsync(client.ClientId, ct) is { } existing &&
                RotatingApplicationManager.Text(await manager.GetStoredPropertiesAsync(existing, ct), RotatingApplicationManager.ManagedBy)
                    == RotatingApplicationManager.ManagedByUi)
            {
                logger.LogError("{Client} of Identity:ServiceClients was made in the admin UI; it is left as it is. " +
                    "Delete it there, or remove it from the configuration.", client.ClientId);
                continue;
            }
            await UpsertAsync(applications, new OpenIddictApplicationDescriptor
            {
                ClientId = client.ClientId,
                ClientSecret = client.ClientSecret,
                ClientType = ClientTypes.Confidential,
                DisplayName = string.IsNullOrWhiteSpace(client.DisplayName) ? client.ClientId : client.DisplayName.Trim(),
                Permissions =
                {
                    Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials,
                    Permissions.Prefixes.Scope + IdentityClaims.ApiScope,
                },
            }, ct, logger);
        }
    }

    /// <summary>
    /// Elsa Studio signs the user in by itself, for the tenant it asks for: the same user, membership and tenant checks
    /// as the Blazor client's. Less than that client gets: no refresh token and no revocation; a new access token comes
    /// from this service's own sign-in cookie. Without redirect URIs nothing is registered.
    /// </summary>
    private static async Task EnsureStudioClientAsync(IOpenIddictApplicationManager applications, BlazorClientOptions options,
        string displayName, string scope, ILogger logger, CancellationToken ct)
    {
        if (options.RedirectUris.Count == 0) return;
        var studio = new OpenIddictApplicationDescriptor
        {
            ClientId = options.ClientId,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Implicit,
            DisplayName = displayName,
            Permissions =
            {
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.EndSession,
                Permissions.GrantTypes.AuthorizationCode, Permissions.ResponseTypes.Code,
                Permissions.Scopes.Profile, Permissions.Scopes.Email, Permissions.Prefixes.Scope + scope,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        foreach (var uri in options.RedirectUris) studio.RedirectUris.Add(new Uri(uri));
        foreach (var uri in options.PostLogoutRedirectUris) studio.PostLogoutRedirectUris.Add(new Uri(uri));
        await UpsertAsync(applications, studio, ct, logger);
    }

  /// <summary>
  /// Creates or updates a client from configuration (marked managed_by=config: the admin UI shows it, never edits it).
  /// The configured secret wins, except around a rotation done in the admin UI (RotatingApplicationManager):
  /// <list type="bullet">
  /// <item>it is the pending next secret: the secret store was updated, so the rotation completes here;</item>
  /// <item>the secret was rotated in the UI and configuration still has an older one: the rotated secret stays (a warning
  /// says to update the secret store), so a restart never locks the client out.</item>
  /// </list>
  /// </summary>
  private static async Task UpsertAsync(IOpenIddictApplicationManager applications, OpenIddictApplicationDescriptor descriptor, CancellationToken ct,
      ILogger? logger = null)
    {
        descriptor.Properties[RotatingApplicationManager.ManagedBy] = JsonSerializer.SerializeToElement(RotatingApplicationManager.ManagedByConfig);
        var manager = (RotatingApplicationManager)applications;
        if (await manager.FindByClientIdAsync(descriptor.ClientId!, ct) is not { } existing)
        {
            await manager.CreateAsync(descriptor, ct);
            return;
        }

        var stored = await manager.GetStoredPropertiesAsync(existing, ct);
        foreach (var key in new[] { RotatingApplicationManager.NextSecret, RotatingApplicationManager.NextSecretCreated,
                     RotatingApplicationManager.NextSecretUsed, RotatingApplicationManager.SecretRotated })
            if (stored.TryGetValue(key, out var value)) descriptor.Properties[key] = value;

        string? promote = null;
        if (descriptor.ClientSecret is { Length: > 0 } configured)
        {
            var current = await manager.GetSecretHashAsync(existing, ct);
            if (await manager.IsCurrentSecretAsync(existing, configured, ct))
                descriptor.ClientSecret = current; // unchanged: keep the hash as it is
            else if (await manager.IsNextSecretAsync(existing, configured, ct))
            {
                promote = RotatingApplicationManager.Text(stored, RotatingApplicationManager.NextSecret);
                descriptor.ClientSecret = current;
                foreach (var key in new[] { RotatingApplicationManager.NextSecret, RotatingApplicationManager.NextSecretCreated, RotatingApplicationManager.NextSecretUsed })
                    descriptor.Properties.Remove(key);
                descriptor.Properties[RotatingApplicationManager.SecretRotated] = JsonSerializer.SerializeToElement(DateTimeOffset.UtcNow.ToString("O"));
                logger?.LogInformation("The configured secret of {Client} is its rotated one: the rotation is complete.", descriptor.ClientId);
            }
            else if (stored.ContainsKey(RotatingApplicationManager.SecretRotated))
            {
                descriptor.ClientSecret = current;
                logger?.LogWarning("The configured secret of {Client} is older than the one rotated in the admin UI; the rotated one stays. Update the secret store.", descriptor.ClientId);
            }
            else
                foreach (var key in new[] { RotatingApplicationManager.NextSecret, RotatingApplicationManager.NextSecretCreated, RotatingApplicationManager.NextSecretUsed })
                    descriptor.Properties.Remove(key); // a new secret from the deployment: it replaces the current one
        }

        await manager.UpdateAsync(existing, descriptor, ct);
        if (promote is not null) await manager.SetSecretHashAsync(existing, promote, ct);
    }

    private static async Task SeedDataAsync(IServiceProvider services, SeedOptions seed, ILogger logger, CancellationToken ct)
    {
        var db = services.GetRequiredService<IdentityDb>();
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var role in IdentityClaims.PlatformRoles)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        foreach (var tenant in seed.Tenants)
            if (!await db.Tenants.AnyAsync(t => t.TenantId == tenant.Id, ct))
                db.Tenants.Add(new TenantSettings { TenantId = tenant.Id, DisplayName = tenant.DisplayName, RequireMfa = tenant.RequireMfa });
        await db.SaveChangesAsync(ct);

        foreach (var entry in seed.Users)
        {
            var user = await users.FindByEmailAsync(entry.Email);
            if (user is null)
            {
                user = new ApplicationUser { UserName = entry.Email, Email = entry.Email, EmailConfirmed = true, DisplayName = entry.DisplayName };
                var created = await users.CreateAsync(user, entry.Password);
                if (!created.Succeeded)
                {
                    logger.LogError("Seeding {Email} failed: {Errors}", entry.Email, string.Join("; ", created.Errors.Select(e => e.Description)));
                    continue;
                }
                logger.LogInformation("Seeded account {Email}.", entry.Email);
            }

            foreach (var role in entry.PlatformRoles)
                if (!await users.IsInRoleAsync(user, role)) await users.AddToRoleAsync(user, role);

            foreach (var m in entry.Memberships)
            {
                if (await db.TenantMemberships.AnyAsync(x => x.UserId == user.Id && x.TenantId == m.Tenant, ct)) continue;
                db.TenantMemberships.Add(new TenantMembership
                {
                    UserId = user.Id, TenantId = m.Tenant, Role = m.Role, Status = MembershipStatus.Active, JoinedAt = DateTimeOffset.UtcNow,
                });
                if (m.DisplayName is not null)
                    db.TenantProfiles.Add(new TenantProfile { UserId = user.Id, TenantId = m.Tenant, DisplayName = m.DisplayName });
            }
            await db.SaveChangesAsync(ct);
        }
    }



}
