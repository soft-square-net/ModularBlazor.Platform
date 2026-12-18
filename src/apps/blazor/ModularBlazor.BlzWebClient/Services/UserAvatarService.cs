using System.Net.Http.Headers;
using Microsoft.AspNetCore.Components.Authorization;
using soft.square.net.ModularBlazor.Abstractions.Users;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// <see cref="IUserAvatars"/> over the identity service, and the changes of the user's own picture. Pictures are kept in
/// memory for the signed-in user and tenant only.
/// </summary>
public sealed class UserAvatarService : IUserAvatars, IDisposable
{
  private const string Own = "api/account/me/avatar";

  private readonly IHttpClientFactory _clients;
  private readonly AuthenticationStateProvider _authentication;
  private readonly Dictionary<string, Task<string?>> _cache = new(StringComparer.Ordinal);
  private string? _owner;

  public UserAvatarService(IHttpClientFactory clients, AuthenticationStateProvider authentication)
  {
    _clients = clients;
    _authentication = authentication;
    _authentication.AuthenticationStateChanged += Forget;
  }

  public event Action? Changed;

  public async Task<string?> GetAsync(string userId, string? version, CancellationToken ct = default)
  {
    if (version is null) return null;
    var tenant = await TenantAsync();
    return tenant is null
        ? null
        : await CachedAsync($"{userId}|{version}",
            $"api/tenants/{Uri.EscapeDataString(tenant)}/avatars/{Uri.EscapeDataString(userId)}?v={Uri.EscapeDataString(version)}");
  }

  public async Task<string?> GetOwnAsync(CancellationToken ct = default)
  {
    await TenantAsync();
    return _owner is null ? null : await CachedAsync("own", Own);
  }

  /// <summary>false: the identity service refused the picture.</summary>
  public async Task<bool> SetOwnAsync(Stream picture, string contentType)
  {
    using var content = new StreamContent(picture);
    if (MediaTypeHeaderValue.TryParse(contentType, out var type)) content.Headers.ContentType = type;
    using var response = await Identity().PutAsync(Own, content);
    if (!response.IsSuccessStatusCode) return false;
    OwnChanged();
    return true;
  }

  public async Task<bool> RemoveOwnAsync()
  {
    using var response = await Identity().DeleteAsync(Own);
    if (!response.IsSuccessStatusCode) return false;
    OwnChanged();
    return true;
  }

  private HttpClient Identity() => _clients.CreateClient(AuthServiceExtensions.IdentityClient);

  private void OwnChanged()
  {
    _cache.Remove("own");
    Changed?.Invoke();
  }

  private async Task<string?> CachedAsync(string key, string url)
  {
    if (!_cache.TryGetValue(key, out var picture)) _cache[key] = picture = ReadAsync(key, url);
    return await picture;
  }

  private async Task<string?> ReadAsync(string key, string url)
  {
    await Task.Yield(); // so a failure can take the entry out again
    try
    {
      using var response = await Identity().GetAsync(url);
      if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
      if (!response.IsSuccessStatusCode) { _cache.Remove(key); return null; }
      var type = response.Content.Headers.ContentType?.MediaType ?? "image/webp";
      return $"data:{type};base64,{Convert.ToBase64String(await response.Content.ReadAsByteArrayAsync())}";
    }
    catch (Exception)
    {
      // No token, or the service did not answer: initials for now, and a later call tries again.
      _cache.Remove(key);
      return null;
    }
  }

  /// <summary>The signed-in user's tenant; the cache is emptied when the user or tenant changes.</summary>
  private async Task<string?> TenantAsync()
  {
    var user = (await _authentication.GetAuthenticationStateAsync()).User;
    var tenant = user.FindFirst("tenant")?.Value;
    var owner = user.Identity?.IsAuthenticated == true ? $"{user.FindFirst("sub")?.Value}|{tenant}" : null;
    if (owner != _owner)
    {
      _cache.Clear();
      _owner = owner;
    }
    return owner is null ? null : tenant;
  }

  private void Forget(Task<AuthenticationState> state)
  {
    _cache.Clear();
    _owner = null;
    Changed?.Invoke();
  }

  public void Dispose() => _authentication.AuthenticationStateChanged -= Forget;
}
