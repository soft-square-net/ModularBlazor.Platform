using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Net.Http.Headers;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// <see cref="IUserSearch"/> over the identity service's member search. A caller who holds
/// <see cref="UserPermissions.EmailRead"/> is searched for with the host's members client
/// (<c>POST /api/service/tenants/{tenant}/member-search</c>, email addresses included): the permission is checked here,
/// and the identity service trusts this host for it. Everyone else, or every caller when the members client has no
/// secret, is searched for with their own token (<c>POST /api/tenants/{tenant}/member-search</c>), names only.
/// </summary>
internal sealed class IdentityServiceUserSearch(IHttpClientFactory clients, IHttpContextAccessor accessor, ITenantContext tenant,
    IAccessScopes access, MembersClientTokens tokens, IConfiguration configuration, ILogger<IdentityServiceUserSearch> log) : IUserSearch
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<UserSearchPage> SearchAsync(UserSearchRequest request, CancellationToken ct = default)
    {
        if (request.Skip < 0) throw new ArgumentException("skip must not be negative.", nameof(request));
        if (request.Take is < 1 or > UserSearchRequest.MaxTake) throw new ArgumentException($"take must be 1 to {UserSearchRequest.MaxTake}.", nameof(request));
        if (request.Q?.Trim() is { Length: > UserSearchRequest.MaxQueryLength })
            throw new ArgumentException($"The search text has more than {UserSearchRequest.MaxQueryLength} characters.", nameof(request));
        var ids = request.Ids?.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids is { Length: > UserSearchRequest.MaxIds }) throw new ArgumentException($"At most {UserSearchRequest.MaxIds} ids in one call.", nameof(request));
        if (ids is { Length: 0 }) return new UserSearchPage([], false, false);

        var http = accessor.HttpContext;
        if (http?.User.Identity?.IsAuthenticated != true || tenant.TenantId is not { } tenantId)
            throw new UserNamesUnavailableException("there is no signed-in caller with a tenant");
        var baseUrl = IdentityServiceAddress.Of(configuration) ?? throw new UserNamesUnavailableException("Auth:Authority is not set");

        var emails = tokens.IsConfigured && await access.HasPermissionAsync(UserPermissions.EmailRead, ct);
        var input = new Input(request.Q?.Trim(), request.Skip, request.Take, ids, emails);
        var tenantPath = Uri.EscapeDataString(tenantId);

        if (emails)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var token = await tokens.GetAsync(baseUrl, ct);
                if (token is null) break; // logged by the token cache: names only, as for everyone else
                using var response = await SendAsync(new Uri(baseUrl, $"api/service/tenants/{tenantPath}/member-search"), input,
                    new AuthenticationHeaderValue("Bearer", token).ToString(), tenantId, ct);
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) { tokens.Forget(); continue; }
                if (response.IsSuccessStatusCode) return await ReadAsync(response, ids, emails: true, ct);
                log.LogWarning("The identity service answered {Status} to the members client's search for tenant {Tenant}; searching by name only",
                    (int)response.StatusCode, tenantId);
                break;
            }
        }

        using (var response = await SendAsync(new Uri(baseUrl, $"api/tenants/{tenantPath}/member-search"), input with { IncludeEmails = false },
                   http.Request.Headers.Authorization.ToString(), tenantId, ct))
        {
            if (response.StatusCode == HttpStatusCode.Forbidden)
                throw new UnauthorizedAccessException($"Only active members of tenant '{tenantId}' may search its members.");
            if (response.StatusCode == HttpStatusCode.BadRequest)
                throw new ArgumentException("The identity service refused the search.", nameof(request));
            if (!response.IsSuccessStatusCode)
            {
                log.LogWarning("The identity service answered {Status} to a member search for tenant {Tenant}", (int)response.StatusCode, tenantId);
                throw new UserNamesUnavailableException($"the identity service answered {(int)response.StatusCode}");
            }
            return await ReadAsync(response, ids, emails: false, ct);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(Uri url, Input input, string authorization, string tenantId, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(input, options: Json) };
        message.Headers.TryAddWithoutValidation(HeaderNames.Authorization, authorization);
        try
        {
            return await clients.CreateClient(IdentityServiceUserNames.HttpClientName).SendAsync(message, ct);
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "The identity service could not be reached for a member search of tenant {Tenant}", tenantId);
            throw new UserNamesUnavailableException("the identity service did not answer", e);
        }
    }

    /// <summary>Only the fields of the contract, only asked-for ids, and addresses only when the caller may see them.</summary>
    private static async Task<UserSearchPage> ReadAsync(HttpResponseMessage response, string[]? ids, bool emails, CancellationToken ct)
    {
        Output? output;
        try { output = await response.Content.ReadFromJsonAsync<Output>(Json, ct); }
        catch (JsonException e) { throw new UserNamesUnavailableException("the identity service sent an answer that is not a member list", e); }
        var items = (output?.Items ?? [])
            .Where(i => !string.IsNullOrWhiteSpace(i.UserId) && !string.IsNullOrWhiteSpace(i.DisplayName)
                && (ids is null || ids.Contains(i.UserId, StringComparer.Ordinal)))
            .Select(i => new UserSummary(i.UserId!, i.DisplayName!.Trim(), emails && !string.IsNullOrWhiteSpace(i.Email) ? i.Email.Trim() : null,
                string.Equals(i.Status, UserStatuses.Suspended, StringComparison.OrdinalIgnoreCase) ? UserStatuses.Suspended : UserStatuses.Active) { AvatarVersion = i.AvatarVersion })
            .ToList();
        return new UserSearchPage(items, output?.HasMore == true, emails);
    }

    private sealed record Input(string? Q, int Skip, int Take, IReadOnlyList<string>? Ids, bool IncludeEmails);

    private sealed record Output(List<OutputItem>? Items, bool HasMore);

    private sealed record OutputItem(string? UserId, string? DisplayName, string? Email, string? Status, string? AvatarVersion);
}

/// <summary>Where the identity service is reached: <c>Auth:UserNames:BaseUrl</c> (an internal address), else <c>Auth:Authority</c>.</summary>
internal static class IdentityServiceAddress
{
    public static Uri? Of(IConfiguration configuration)
    {
        var url = configuration["Auth:UserNames:BaseUrl"] is { Length: > 0 } internalUrl ? internalUrl : configuration["Auth:Authority"];
        return Uri.TryCreate(url?.TrimEnd('/') + "/", UriKind.Absolute, out var uri) ? uri : null;
    }
}

/// <summary>
/// Access tokens of the host's members client (<c>Auth:Members:ClientId</c>, default <c>webapi-members</c>, and
/// <c>Auth:Members:ClientSecret</c> from a secret store), scope <c>identity.members</c>. Kept until shortly before they
/// expire. Without a secret the client is not used at all.
/// </summary>
internal sealed class MembersClientTokens(IHttpClientFactory clients, IConfiguration configuration, TimeProvider clock, ILogger<MembersClientTokens> log)
{
    public const string Scope = "identity.members";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private (string Value, DateTimeOffset Until)? _token;

    private string ClientId => configuration["Auth:Members:ClientId"] is { Length: > 0 } id ? id : "webapi-members";
    private string? Secret => configuration["Auth:Members:ClientSecret"] is { Length: > 0 } secret ? secret : null;

    public bool IsConfigured => Secret is not null;

    public void Forget() => _token = null;

    /// <summary>A token, or null when the identity service refuses the client or does not answer (logged).</summary>
    public async Task<string?> GetAsync(Uri baseUrl, CancellationToken ct)
    {
        if (_token is { } cached && cached.Until > clock.GetUtcNow()) return cached.Value;
        await _gate.WaitAsync(ct);
        try
        {
            if (_token is { } again && again.Until > clock.GetUtcNow()) return again.Value;
            if (Secret is not { } secret) return null;
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUrl, "connect/token"))
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = ClientId,
                    ["client_secret"] = secret,
                    ["scope"] = Scope,
                }),
            };
            try
            {
                using var response = await clients.CreateClient(IdentityServiceUserNames.HttpClientName).SendAsync(message, ct);
                if (!response.IsSuccessStatusCode)
                {
                    log.LogError("The identity service refused the {Client} client ({Status}): member search shows no email addresses. Check its id and secret.",
                        ClientId, (int)response.StatusCode);
                    return null;
                }
                var token = await response.Content.ReadFromJsonAsync<TokenResponse>(ct);
                if (token is not { AccessToken.Length: > 0 }) return null;
                var lifetime = TimeSpan.FromSeconds(Math.Max(30, token.ExpiresIn));
                _token = (token.AccessToken, clock.GetUtcNow() + lifetime - TimeSpan.FromSeconds(Math.Min(60, lifetime.TotalSeconds / 2)));
                return token.AccessToken;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                log.LogWarning(e, "The identity service could not be reached for the {Client} client's token", ClientId);
                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
