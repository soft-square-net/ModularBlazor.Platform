using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Contracts.Security;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// <see cref="IMemberAddresses"/> over the identity service's member search for the host's members client
/// (<c>POST /api/service/tenants/{tenant}/member-search</c> with ids, addresses included). No caller is involved: the
/// mail module asks it from workers and event handlers, and checks its own permissions before anyone sees an address.
/// </summary>
internal sealed class IdentityServiceMemberAddresses(IHttpClientFactory clients, MembersClientTokens tokens, IConfiguration configuration,
    ILogger<IdentityServiceMemberAddresses> log) : IMemberAddresses
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public bool IsAvailable => tokens.IsConfigured && IdentityServiceAddress.Of(configuration) is not null;

    public async Task<IReadOnlyList<MemberAddress>> ResolveAsync(string tenantId, IReadOnlyCollection<string> userIds, CancellationToken ct = default)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length > IMemberAddresses.MaxIds) throw new ArgumentException($"At most {IMemberAddresses.MaxIds} ids in one call.", nameof(userIds));
        if (ids.Length == 0) return [];
        var baseUrl = IdentityServiceAddress.Of(configuration) ?? throw new UserNamesUnavailableException("Auth:Authority is not set");
        if (!tokens.IsConfigured) throw new UserNamesUnavailableException("the members client has no secret (Auth:Members:ClientSecret)");

        var url = new Uri(baseUrl, $"api/service/tenants/{Uri.EscapeDataString(tenantId)}/member-search");
        for (var attempt = 0; ; attempt++)
        {
            var token = await tokens.GetAsync(baseUrl, ct) ?? throw new UserNamesUnavailableException("the identity service refused the members client");
            using var message = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(new Input(null, 0, 1, ids, IncludeEmails: true), options: Json),
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            HttpResponseMessage response;
            try
            {
                response = await clients.CreateClient(IdentityServiceUserNames.HttpClientName).SendAsync(message, ct);
            }
            catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                throw new UserNamesUnavailableException("the identity service did not answer", e);
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) { tokens.Forget(); continue; }
                if (!response.IsSuccessStatusCode)
                {
                    log.LogWarning("The identity service answered {Status} to the members client's address lookup for tenant {Tenant}",
                        (int)response.StatusCode, tenantId);
                    throw new UserNamesUnavailableException($"the identity service answered {(int)response.StatusCode}");
                }

                Output? output;
                try { output = await response.Content.ReadFromJsonAsync<Output>(Json, ct); }
                catch (JsonException e) { throw new UserNamesUnavailableException("the identity service sent an answer that is not a member list", e); }
                return (output?.Items ?? [])
                    .Where(i => i.UserId is { Length: > 0 } id && ids.Contains(id, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(i.Email))
                    .DistinctBy(i => i.UserId, StringComparer.Ordinal)
                    .Select(i => new MemberAddress(i.UserId!, i.Email!.Trim(), string.IsNullOrWhiteSpace(i.DisplayName) ? null : i.DisplayName.Trim(),
                        !string.Equals(i.Status, UserStatuses.Suspended, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }
        }
    }

    private sealed record Input(string? Q, int Skip, int Take, IReadOnlyList<string>? Ids, bool IncludeEmails);

    private sealed record Output(List<OutputItem>? Items, bool HasMore);

    private sealed record OutputItem(string? UserId, string? DisplayName, string? Email, string? Status);
}
