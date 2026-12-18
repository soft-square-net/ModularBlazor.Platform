using Microsoft.AspNetCore.Components.Authorization;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// Whether the signed-in user administers the token's tenant. Tenant roles are memberships on the identity service and
/// are not in the token, so this asks it after sign-in. It only decides what the menu shows: the admin API checks every
/// call itself. A platform admin (the token's role) has the Administration menu already and is not asked about.
/// </summary>
public sealed class TenantAdminStatus(AccountApi api, AuthenticationStateProvider authentication)
{
  private int _version; // the latest sign-in state wins

  public bool IsTenantAdmin { get; private set; }

  public event Action? Changed;

  public void Start()
  {
    authentication.AuthenticationStateChanged += task => _ = ApplyAsync(task);
    _ = ApplyAsync(authentication.GetAuthenticationStateAsync());
  }

  private async Task ApplyAsync(Task<AuthenticationState> state)
  {
    var version = ++_version;
    var admin = false;
    try
    {
      var user = (await state).User;
      if (user.Identity?.IsAuthenticated is true && !user.IsInRole(ModuleManager.PlatformAdminRole)
          && user.FindFirst("tenant")?.Value is { Length: > 0 } tenant)
        admin = (await api.GetMemberAsync(tenant)).IsTenantAdmin;
    }
    catch (Exception e)
    {
      Console.Error.WriteLine($"Whether you administer this tenant could not be read: {e.Message}");
    }
    if (version != _version || admin == IsTenantAdmin) return;
    IsTenantAdmin = admin;
    Changed?.Invoke();
  }
}
