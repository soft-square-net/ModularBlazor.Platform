using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Net.Http.Headers;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// <see cref="IUserNames"/> over the identity service's <c>POST /api/tenants/{tenant}/user-names</c>, with the caller's
/// bearer token, so this host holds no credential that could read accounts. The address is <c>Auth:Authority</c>, or
/// <c>Auth:UserNames:BaseUrl</c> when the service is reached on another (internal) one.
/// </summary>
internal sealed class IdentityServiceUserNames(IHttpClientFactory clients, IHttpContextAccessor accessor, ITenantContext tenant,
    IConfiguration configuration, ILogger<IdentityServiceUserNames> log) : IUserNames
{
    public const string HttpClientName = "user-names";

    public async Task<IReadOnlyList<UserDisplayName>> ResolveAsync(IReadOnlyCollection<string> userIds, CancellationToken ct = default)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length > IUserNames.MaxIds) throw new ArgumentException($"At most {IUserNames.MaxIds} ids in one call.", nameof(userIds));
        if (ids.Length == 0) return [];

        var http = accessor.HttpContext;
        if (http?.User.Identity?.IsAuthenticated != true || tenant.TenantId is not { } tenantId)
            throw new UserNamesUnavailableException("there is no signed-in caller with a tenant");
        var baseUrl = configuration["Auth:UserNames:BaseUrl"] is { Length: > 0 } internalUrl ? internalUrl : configuration["Auth:Authority"];
        if (string.IsNullOrWhiteSpace(baseUrl)) throw new UserNamesUnavailableException("Auth:Authority is not set");

        using var message = new HttpRequestMessage(HttpMethod.Post,
            new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), $"api/tenants/{Uri.EscapeDataString(tenantId)}/user-names"))
        {
            Content = JsonContent.Create(new UserNamesRequest(ids))
        };
        message.Headers.TryAddWithoutValidation(HeaderNames.Authorization, http.Request.Headers.Authorization.ToString());

        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(message, ct);
            if (response.StatusCode == HttpStatusCode.Forbidden)
                throw new UnauthorizedAccessException($"Only active members of tenant '{tenantId}' may read its members' names.");
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("The identity service answered {Status} to a user-names request for tenant {Tenant}", (int)response.StatusCode, tenantId);
                throw new UserNamesUnavailableException($"the identity service answered {(int)response.StatusCode}");
            }
            var names = await response.Content.ReadFromJsonAsync<List<UserDisplayName>>(ct) ?? [];
            // Only what was asked for, and only the two fields of the record, whatever the service sends.
            return names.Where(n => ids.Contains(n.UserId, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(n.DisplayName)).ToArray();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "The identity service could not be reached for the user names of tenant {Tenant}", tenantId);
            throw new UserNamesUnavailableException("the identity service did not answer", e);
        }
    }
}
