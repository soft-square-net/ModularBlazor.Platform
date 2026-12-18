using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.ModularBlazor.BlzWebClient.Auth;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The identity service's self-service account API (<c>/api/account/me</c>) with the signed-in user's token. The user is
/// the token's; a tenant's profile is that of the token's tenant. While acting as another member it can only be read.
/// </summary>
public sealed class AccountApi(IHttpClientFactory httpClients)
{
  private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

  public sealed record Account(string UserId, string? Email, string? DisplayName, string? Language, string? AvatarVersion = null);

  public sealed record Member(string Tenant, string TenantName, string? DisplayName, string? EffectiveName, string? JobTitle,
      string? PhoneNumber, bool SharePhone, bool CanEditName, bool IsTenantAdmin = false);

  public Task<Account> GetAsync() => SendAsync<Account>(HttpMethod.Get, "", null);

  /// <summary>null leaves a value as it is.</summary>
  public Task<Account> SaveAsync(string? displayName, string? language) =>
      SendAsync<Account>(HttpMethod.Put, "", new { displayName, language });

  public Task<Member> GetMemberAsync(string tenant) => SendAsync<Member>(HttpMethod.Get, $"/tenants/{Uri.EscapeDataString(tenant)}", null);

  /// <summary>null leaves a value as it is, "" clears it.</summary>
  public Task<Member> SaveMemberAsync(string tenant, string? displayName, string? phoneNumber, bool? sharePhone) =>
      SendAsync<Member>(HttpMethod.Put, $"/tenants/{Uri.EscapeDataString(tenant)}", new { displayName, phoneNumber, sharePhone });

  private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body)
  {
    var http = httpClients.CreateClient(AuthServiceExtensions.IdentityClient);
    using var request = new HttpRequestMessage(method, $"api/account/me{path}")
    {
      Content = body is null ? null : JsonContent.Create(body, options: Json)
    };
    using var response = await http.SendAsync(request);
    if (response.IsSuccessStatusCode)
      return await response.Content.ReadFromJsonAsync<T>(Json) ?? throw new AccountApiException(response.StatusCode, null);

    // A refused value names its field (a validation problem), so the page can say it in its own language.
    string? field = null;
    try
    {
      var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
      if (problem.ValueKind == JsonValueKind.Object && problem.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
        field = errors.EnumerateObject().Select(p => p.Name).FirstOrDefault();
    }
    catch (Exception e) when (e is JsonException or NotSupportedException) { }
    throw new AccountApiException(response.StatusCode, field);
  }
}

public sealed class AccountApiException(HttpStatusCode status, string? field) : Exception($"HTTP {(int)status}")
{
  public HttpStatusCode Status { get; } = status;
  public string? Field { get; } = field;
}
