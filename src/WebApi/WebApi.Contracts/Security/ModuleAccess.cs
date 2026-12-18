using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Contracts.Security;

/// <summary>
/// For a module whose rights live in its own data rather than in tenant grants (Organization: its customer admins and the
/// people of an org): says whether the caller has any. The host asks it when it builds the menus of a signed-in user who
/// administers nothing and holds none of the module's permissions, and keeps the module's menu when the answer is yes, or
/// when there is none (the check failed or was too slow). It only decides what the menu shows: the module's endpoints
/// check every call themselves.
/// <para>
/// Declare it in <see cref="ModuleManifest.Providers"/> as <c>new(ProviderContracts.ModuleAccess, key)</c> and register it
/// scoped, e.g. <c>services.AddScoped&lt;IModuleAccessCheck, OrganizationAccessCheck&gt;()</c>. It runs as the caller, with
/// or without a tenant (<see cref="ITenantContext.Tenant"/> may be null). The module must declare permissions
/// (<see cref="ModuleManifest.Permissions"/>): a module without any hides its menu from nobody, so it is never asked.
/// </para>
/// </summary>
public interface IModuleAccessCheck
{
    /// <summary>The key declared in the manifest.</summary>
    string Key { get; }

    /// <summary>Whether the caller has any right in this module. It runs when menus load: keep it cheap.</summary>
    Task<ModuleAccessResult> CheckAsync(ModuleAccessRequest request, CancellationToken ct = default);
}

/// <summary>Nothing to send: the caller is the request's.</summary>
public sealed record ModuleAccessRequest;

/// <param name="HasAccess">The caller has some right in the module.</param>
public sealed record ModuleAccessResult(bool HasAccess);

/// <summary>The host side of <see cref="IModuleAccessCheck"/>.</summary>
public interface IModuleAccessChecks
{
    /// <summary>
    /// Asks the access check of each of these modules that declares one, as the caller, in process or over HTTP.
    /// Modules that declare none are not in the answer.
    /// </summary>
    Task<IReadOnlyList<ProviderAnswer<ModuleAccessResult>>> AskAsync(IReadOnlyCollection<string> moduleIds, CancellationToken ct = default);
}
