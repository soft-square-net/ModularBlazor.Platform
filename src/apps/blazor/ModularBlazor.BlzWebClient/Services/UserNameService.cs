using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Users;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// <see cref="IUserNameService"/> over the gateway ("WebApi" client: the user's token, which carries the tenant). Names,
/// and ids that have none, are kept for a few minutes for the signed-in user and tenant only.
/// </summary>
internal sealed class UserNameService : IUserNameService, IDisposable
{
    private const int BatchSize = 200; // the server's limit
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly IHttpClientFactory _clients;
    private readonly AuthenticationStateProvider _authentication;
    private readonly Dictionary<string, (DateTimeOffset Until, string? Name)> _cache = new(StringComparer.Ordinal);
    private string? _owner;

    public UserNameService(IHttpClientFactory clients, AuthenticationStateProvider authentication)
    {
        _clients = clients;
        _authentication = authentication;
        _authentication.AuthenticationStateChanged += Forget;
    }

    public async Task<IReadOnlyDictionary<string, string>> ResolveAsync(IEnumerable<string?> userIds, CancellationToken ct = default)
    {
        var user = (await _authentication.GetAuthenticationStateAsync()).User;
        var owner = OwnerOf(user);
        if (owner != _owner)
        {
            _cache.Clear();
            _owner = owner;
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (owner is null) return result;

        var now = DateTimeOffset.UtcNow;
        var missing = new List<string>();
        foreach (var id in userIds.OfType<string>().Where(id => id.Length > 0).Distinct(StringComparer.Ordinal))
        {
            if (!_cache.TryGetValue(id, out var cached) || cached.Until <= now) missing.Add(id);
            else if (cached.Name is not null) result[id] = cached.Name;
        }

        foreach (var batch in missing.Chunk(BatchSize))
        {
            List<Name> names;
            try
            {
                using var response = await _clients.CreateClient(HttpClientNames.WebApi)
                    .PostAsJsonAsync("api/identity/users/names", new { ids = batch }, ct);
                if (!response.IsSuccessStatusCode) break; // nothing is cached, so a later call tries again
                names = await response.Content.ReadFromJsonAsync<List<Name>>(ct) ?? [];
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !ct.IsCancellationRequested))
            {
                break;
            }

            if (owner != _owner) return new Dictionary<string, string>(); // signed out or switched tenant meanwhile
            var until = DateTimeOffset.UtcNow + Lifetime;
            foreach (var id in batch) _cache[id] = (until, null);
            foreach (var name in names)
            {
                _cache[name.UserId] = (until, name.DisplayName);
                result[name.UserId] = name.DisplayName;
            }
        }
        return result;
    }

    private static string? OwnerOf(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true ? $"{user.FindFirst("sub")?.Value}|{user.FindFirst("tenant")?.Value}" : null;

    private void Forget(Task<AuthenticationState> state)
    {
        _cache.Clear();
        _owner = null;
    }

    public void Dispose() => _authentication.AuthenticationStateChanged -= Forget;

    private sealed record Name(string UserId, string DisplayName);
}
