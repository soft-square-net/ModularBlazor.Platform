using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Units;
using soft.square.net.WebApi.Contracts.WorkItems;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Security;

public static class SecurityHostExtensions
{
    /// <summary>
    /// Authentication and authorization on every replica (the replica has the final say; see the auth design):
    /// <list type="bullet">
    /// <item>JWT bearer tokens from the identity service: <c>Auth:Authority</c> (OIDC discovery, JWKS) and
    /// <c>Auth:Audience</c> (default <c>modular-webapi</c>). Without an authority, the standard
    /// <c>Authentication:Schemes:Bearer</c> section applies, which <c>dotnet user-jwts</c> writes for development tokens.</item>
    /// <item>Fallback policy: every endpoint needs a signed-in caller unless it allows anonymous access.</item>
    /// <item>Permissions: <see cref="PermissionRequirement"/> evaluated against grants (server side, per tenant, time-windowed)
    /// and platform roles; <see cref="IAccessScopes"/> and <see cref="IGrantStore"/> for modules.</item>
    /// </list>
    /// </summary>
    public static IHostApplicationBuilder AddPlatformSecurity(this IHostApplicationBuilder builder, string brokerConnectionName)
    {
        var services = builder.Services;
        var configuration = builder.Configuration;

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false; // keep "sub", "role", "tenant" as issued
                options.TokenValidationParameters.NameClaimType = PlatformClaims.Name;
                options.TokenValidationParameters.RoleClaimType = PlatformClaims.Role;
                if (configuration["Auth:Authority"] is { Length: > 0 } authority)
                {
                    options.Authority = authority;
                    options.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
                    // The host's own audience, and the ones accepted on some addresses only (the Elsa run viewer's).
                    RestrictedAudiences.Apply(options, configuration["Auth:Audience"] ?? "modular-webapi");
                }
            });

        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        });
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton<PlatformRolePermissions>();
        services.AddSingleton<GrantCache>();
        services.AddScoped<ScopeUser>();
        services.AddScoped<IAccessScopes, AccessScopes>();
        services.AddScoped<IGrantStore, GrantStore>();
        services.AddSingleton<IPermissionCatalog, PermissionCatalog>();
        services.AddSingleton<IWorkItemTypeCatalog, WorkItemTypeCatalog>();
        // Display names of tenant members, from the identity service, asked with the caller's own token.
        services.AddHttpClient(IdentityServiceUserNames.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddScoped<IUserNames, IdentityServiceUserNames>();
        // Members for user pickers: the caller's token (names), or the members client for callers allowed to see addresses.
        services.AddSingleton<MembersClientTokens>();
        services.AddScoped<IUserSearch, IdentityServiceUserSearch>();
        // Members' addresses for the mail module (members client, also outside requests).
        services.AddSingleton<soft.square.net.WebApi.Contracts.Mail.IMemberAddresses, IdentityServiceMemberAddresses>();
        // Whether the caller may see a process's run, asked of the module that owns the run's record, with their token.
        services.AddHttpClient(RunRecordAccess.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<IRunRecordAccess, RunRecordAccess>();
        // Who belongs to an organization unit, from the loaded module that says (IUnitMembershipSource: Organization).
        services.AddSingleton<UnitMembershipSources>();
        services.AddSingleton<IModuleLifecycleObserver>(sp => sp.GetRequiredService<UnitMembershipSources>());
        services.AddScoped<IUnitMemberships, UnitMemberships>();
        // Impersonation: the module that owns sessions (IActingSessionSource) and the permissions nobody holds while acting.
        services.AddSingleton<ActingSessionSources>();
        services.AddSingleton<IModuleLifecycleObserver>(sp => sp.GetRequiredService<ActingSessionSources>());
        services.AddSingleton<ActingBlockedPermissions>();
        // A module's own service client gets the rights its manifest declares, in each tenant, while the module is active.
        services.AddSingleton<ServiceClientGrants>();

        // Development only: Access:DevGrants, written at startup (people found through the members client) and, for
        // anyone not found then, when they first call the API (UsePlatformSecurity).
        if (builder.Environment.IsDevelopment())
        {
            services.AddSingleton<DevGrants>();
            services.AddSingleton<IDevGrantAccounts, IdentityServiceDevGrantAccounts>();
            services.AddSingleton<DevGrantStartup>();
            services.AddHostedService(sp => sp.GetRequiredService<DevGrantStartup>());
            services.AddSingleton<IModuleLifecycleObserver>(sp => sp.GetRequiredService<DevGrantStartup>());
        }

        // Grants live in the tenant store when there is one (migrated with it), otherwise in memory (single local instance).
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString(TenancyHostExtensions.StoreConnectionName)))
            services.AddScoped<IGrantRepository, EfGrantRepository>();
        else
            services.AddSingleton<IGrantRepository, InMemoryGrantRepository>();

        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString(brokerConnectionName)))
        {
            // The RabbitMQ client is registered by AddRuntimeModuleBroadcast (same connection name).
            services.AddSingleton<IGrantChangeBus, RabbitMqGrantChangeBus>();
            services.AddHostedService<GrantChangeSubscriber>();
        }
        else
        {
            services.AddSingleton<IGrantChangeBus, LocalGrantChangeBus>();
        }
        return builder;
    }

    /// <summary>
    /// Authentication, then tenant resolution (it reads the token's tenant claim), then the impersonation check, then
    /// authorization (grants are per tenant). Call after <c>UseRouting</c>.
    /// </summary>
    public static IApplicationBuilder UsePlatformSecurity(this IApplicationBuilder app)
    {
        app.UseAuthentication();
        app.UseTenancy();
        // Impersonated tokens (claim "act"): an active session or nothing, and every write audited with the actor.
        app.UseMiddleware<ActingMiddleware>();
        // Development only: Access:DevGrants (grants a dev setup needs, by email), before permissions are checked.
        if (app.ApplicationServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
            app.UseMiddleware<DevGrantSeeder>();
        app.UseAuthorization();
        return app;
    }
}

/// <summary>The work-item types declared by every installed module (from this pool's module catalog).</summary>
internal sealed class WorkItemTypeCatalog(ModuleRuntime runtime) : IWorkItemTypeCatalog
{
    public async Task<IReadOnlyList<ModuleWorkItemTypes>> ListAsync(CancellationToken ct = default) =>
        (await runtime.ListAsync(ct))
        .Select(s => s.Module)
        .Where(m => m.WorkItemTypes.Count > 0)
        .OrderBy(m => m.Id, StringComparer.Ordinal)
        .Select(m => new ModuleWorkItemTypes(m.Id, m.WorkItemTypes))
        .ToArray();
}

/// <summary>Platform permissions plus those declared by every installed module (from the module catalog).</summary>
internal sealed class PermissionCatalog(ModuleRuntime runtime) : IPermissionCatalog
{
    public async Task<IReadOnlyList<ModulePermissionSet>> ListAsync(CancellationToken ct = default)
    {
        var modules = (await runtime.ListAsync(ct))
            .Select(s => s.Module)
            .Where(m => m.Permissions.Count > 0)
            .OrderBy(m => m.Id)
            .Select(m => new ModulePermissionSet(m.Id, m.Name, m.Permissions));
        return [new ModulePermissionSet("platform", "Platform", PlatformPermissions.All), .. modules];
    }
}
