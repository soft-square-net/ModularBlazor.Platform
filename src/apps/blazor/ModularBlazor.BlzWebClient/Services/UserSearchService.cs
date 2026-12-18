using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Users;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// <see cref="IUserSearchService"/> over the gateway ("WebApi" client: the user's token, which carries the tenant).
/// Searches are not kept; resolved ids (and ids that are not members) are kept for a few minutes for the signed-in user
/// and tenant only, like <see cref="UserNameService"/>.
/// </summary>
internal sealed class UserSearchService : IUserSearchService, IDisposable
{
    private const string Url = "api/identity/users/search";
    private const int BatchSize = 200; // the server's limit
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IHttpClientFactory _clients;
    private readonly AuthenticationStateProvider _authentication;
    private readonly Dictionary<string, (DateTimeOffset Until, UserItem? Item)> _cache = new(StringComparer.Ordinal);
    private string? _owner;

    public UserSearchService(IHttpClientFactory clients, AuthenticationStateProvider authentication)
    {
        _clients = clients;
        _authentication = authentication;
        _authentication.AuthenticationStateChanged += Forget;
    }

    public async Task<UserSearchResult> SearchAsync(string? query, int skip, int take, CancellationToken ct = default)
    {
        var owner = await OwnerAsync();
        if (owner is null) return new UserSearchResult([], false, false);
        Page page;
        try
        {
            using var response = await _clients.CreateClient(HttpClientNames.WebApi)
                .PostAsJsonAsync(Url, new { q = string.IsNullOrWhiteSpace(query) ? null : query.Trim(), skip, take }, ct);
            if (!response.IsSuccessStatusCode) throw new UserSearchException($"The member search answered {(int)response.StatusCode}.");
            page = await response.Content.ReadFromJsonAsync<Page>(Json, ct) ?? new Page([], false, false);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new UserSearchException("The member search did not answer.", e);
        }

        var items = page.Items.Select(ToItem).OfType<UserItem>().ToList();
        if (owner == _owner)
        {
            var until = DateTimeOffset.UtcNow + Lifetime;
            foreach (var item in items) _cache[item.UserId] = (until, item);
        }
        return new UserSearchResult(items, page.HasMore, page.EmailsIncluded);
    }

    public async Task<IReadOnlyDictionary<string, UserItem>> ResolveAsync(IEnumerable<string?> userIds, CancellationToken ct = default)
    {
        var result = new Dictionary<string, UserItem>(StringComparer.Ordinal);
        var owner = await OwnerAsync();
        if (owner is null) return result;

        var now = DateTimeOffset.UtcNow;
        var missing = new List<string>();
        foreach (var id in userIds.OfType<string>().Where(id => id.Length > 0).Distinct(StringComparer.Ordinal))
        {
            if (!_cache.TryGetValue(id, out var cached) || cached.Until <= now) missing.Add(id);
            else if (cached.Item is { } item) result[id] = item;
        }

        foreach (var batch in missing.Chunk(BatchSize))
        {
            Page page;
            try
            {
                using var response = await _clients.CreateClient(HttpClientNames.WebApi)
                    .PostAsJsonAsync(Url, new { ids = batch, take = 1 }, ct);
                if (!response.IsSuccessStatusCode) break; // nothing is cached, so a later call tries again
                page = await response.Content.ReadFromJsonAsync<Page>(Json, ct) ?? new Page([], false, false);
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                break;
            }

            if (owner != _owner) return new Dictionary<string, UserItem>(); // signed out or switched tenant meanwhile
            var until = DateTimeOffset.UtcNow + Lifetime;
            foreach (var id in batch) _cache[id] = (until, null);
            foreach (var item in page.Items.Select(ToItem).OfType<UserItem>())
            {
                if (!batch.Contains(item.UserId, StringComparer.Ordinal)) continue;
                _cache[item.UserId] = (until, item);
                result[item.UserId] = item;
            }
        }
        return result;
    }

    private static UserItem? ToItem(Summary s) =>
        string.IsNullOrWhiteSpace(s.UserId) || string.IsNullOrWhiteSpace(s.DisplayName)
            ? null
            : new UserItem(s.UserId, s.DisplayName, string.IsNullOrWhiteSpace(s.Email) ? null : s.Email,
                string.Equals(s.Status, UserItem.Suspended, StringComparison.OrdinalIgnoreCase) ? UserItem.Suspended : UserItem.Active)
            { AvatarVersion = s.AvatarVersion };

    private async Task<string?> OwnerAsync()
    {
        var user = (await _authentication.GetAuthenticationStateAsync()).User;
        var owner = OwnerOf(user);
        if (owner != _owner)
        {
            _cache.Clear();
            _owner = owner;
        }
        return owner;
    }

    private static string? OwnerOf(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? $"{user.FindFirst("sub")?.Value}|{user.FindFirst("tenant")?.Value}" : null;

    private void Forget(Task<AuthenticationState> state)
    {
        _cache.Clear();
        _owner = null;
    }

    public void Dispose() => _authentication.AuthenticationStateChanged -= Forget;

    private sealed record Page(List<Summary> Items, bool HasMore, bool EmailsIncluded);

    private sealed record Summary(string? UserId, string? DisplayName, string? Email, string? Status, string? AvatarVersion);
}
