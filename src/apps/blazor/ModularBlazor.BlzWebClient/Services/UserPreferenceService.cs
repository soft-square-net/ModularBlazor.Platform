using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using soft.square.net.ModularBlazor.Abstractions.Auth;
using soft.square.net.ModularBlazor.Abstractions.Preferences;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// The signed-in user's preferences (IUserPreferences), kept by the WebApi's "preferences" core module
/// (<c>api/preferences/{module}/{key}</c>). A module's values are fetched once, on first use, and served from memory; they
/// are fetched again after <see cref="MaxAge"/> (another device may have changed them) and whenever the user or tenant
/// changes. A write is seen at once and then sent. Signed out, or without the module on the server, values live in
/// memory for the session only.
/// </summary>
public sealed class UserPreferenceService(IHttpClientFactory httpClients, AuthenticationStateProvider auth, string clientName = soft.square.net.ModularBlazor.Abstractions.HttpClientNames.WebApi)
    : IUserPreferences
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>How long a module's values are served before they are fetched again.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, Dictionary<string, JsonElement>> _modules = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _fetched = new(StringComparer.Ordinal);
    private string? _caller;
    private bool _serverMissing;

    /// <summary>The clock (tests move it).</summary>
    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.UtcNow;

    public event Action<UserPreferenceChange>? Changed;

    public async ValueTask<JsonElement?> GetAsync(string module, string key, CancellationToken cancellationToken = default)
    {
        UserPreferenceLimits.Check(module, key);
        var values = await ModuleAsync(module, cancellationToken);
        return values.TryGetValue(key, out var value) ? value : null;
    }

    public async ValueTask<IReadOnlyDictionary<string, JsonElement>> GetAllAsync(string module, CancellationToken cancellationToken = default)
    {
        if (!UserPreferenceLimits.IsValidModule(module)) throw new ArgumentException($"'{module}' is not a preference module.", nameof(module));
        return new Dictionary<string, JsonElement>(await ModuleAsync(module, cancellationToken), StringComparer.Ordinal);
    }

    public async Task SetAsync(string module, string key, JsonElement? value, CancellationToken cancellationToken = default)
    {
        var (result, message, inner) = await WriteAsync(module, key, value, rollBack: false, cancellationToken);
        if (result.Refused) throw new UserPreferenceException(message!, result.HttpStatus, inner);
    }

    public async Task<PreferenceWriteResult> TrySetAsync(string module, string key, JsonElement? value, CancellationToken cancellationToken = default) =>
        (await WriteAsync(module, key, value, rollBack: true, cancellationToken)).Result;

    /// <summary>
    /// Sets the memory copy at once, then sends it. When the server refuses and <paramref name="rollBack"/> is set, the memory
    /// copy goes back to what it was, so a later read does not show a value the server did not keep.
    /// </summary>
    private async Task<(PreferenceWriteResult Result, string? Message, Exception? Inner)> WriteAsync(string module, string key, JsonElement? value, bool rollBack, CancellationToken cancellationToken)
    {
        UserPreferenceLimits.Check(module, key);
        if (value is { } v) UserPreferenceLimits.CheckValue(v);

        var values = await ModuleAsync(module, cancellationToken);
        var stored = value?.Clone();
        JsonElement? before;
        lock (values)
        {
            before = values.TryGetValue(key, out var old) ? old : null;
            if (stored is { } s) values[key] = s;
            else values.Remove(key);
        }
        Changed?.Invoke(new UserPreferenceChange(module, key, stored));

        if (await CallerAsync() is null || _serverMissing) return (new PreferenceWriteResult(PreferenceWriteStatus.MemoryOnly), null, null);

        var path = $"api/preferences/{Uri.EscapeDataString(module)}/{EscapeKey(key)}";
        HttpResponseMessage response;
        try
        {
            var client = httpClients.CreateClient(clientName);
            response = stored is { } body
                ? await client.PutAsync(path, new StringContent(body.GetRawText(), Encoding.UTF8, "application/json"), cancellationToken)
                : await client.DeleteAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                                      or Microsoft.AspNetCore.Components.WebAssembly.Authentication.AccessTokenNotAvailableException)
        {
            // Unreachable: not a refusal by the server, so the value stays set (it may be sent on a later write).
            return (new PreferenceWriteResult(PreferenceWriteStatus.NotKept), "The preference could not be saved; it stays set until you sign out or reload.", ex);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode) return (PreferenceWriteResult.Saved, null, null);
            if (response.StatusCode == HttpStatusCode.NotFound && response.Content.Headers.ContentType?.MediaType != "application/problem+json")
            {
                _serverMissing = true; // the WebApi has no preferences module: memory only from now on
                return (new PreferenceWriteResult(PreferenceWriteStatus.MemoryOnly), null, null);
            }

            var status = (int)response.StatusCode;
            var result = PreferenceWriteResult.FromStatus(status);
            if (rollBack)
            {
                lock (values)
                {
                    // Only when nobody has set the key since.
                    var now = values.TryGetValue(key, out var cur) ? cur : (JsonElement?)null;
                    if (SameRaw(now, stored))
                    {
                        if (before is { } b) values[key] = b;
                        else values.Remove(key);
                    }
                }
                Changed?.Invoke(new UserPreferenceChange(module, key, before));
            }
            return (result, response.StatusCode switch
            {
                HttpStatusCode.Conflict => $"At most {UserPreferenceLimits.MaxEntries} preferences can be kept.",
                HttpStatusCode.Forbidden => "Preferences are not saved while acting as another member.",
                HttpStatusCode.RequestEntityTooLarge => "The preference is too large.",
                _ => $"The preference could not be saved (HTTP {status}).",
            }, null);
        }
    }

    private static bool SameRaw(JsonElement? a, JsonElement? b) => a is null ? b is null : b is not null && a.Value.GetRawText() == b.Value.GetRawText();

    /// <summary>The cached values of a module for the current caller, fetching them when missing or older than <see cref="MaxAge"/>.</summary>
    private async ValueTask<Dictionary<string, JsonElement>> ModuleAsync(string module, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        List<string>? reloaded = null;
        Dictionary<string, JsonElement> values;
        try
        {
            var caller = await CallerAsync() ?? "";
            if (caller != _caller)
            {
                reloaded = _modules.Keys.ToList();
                _modules.Clear();
                _fetched.Clear();
                (_caller, _serverMissing) = (caller, false);
            }

            var known = _modules.TryGetValue(module, out var cached);
            var fresh = known && (caller.Length == 0 || _serverMissing || !_fetched.TryGetValue(module, out var at) || Now() - at < MaxAge);
            if (fresh) return cached!;

            values = caller.Length == 0 || _serverMissing ? [] : await FetchAsync(module, ct) ?? cached ?? [];
            _modules[module] = values;
            _fetched[module] = Now();
            if (known && !SameValues(cached!, values)) (reloaded ??= []).Add(module);
        }
        finally
        {
            _gate.Release();
        }

        foreach (var m in reloaded ?? []) Changed?.Invoke(new UserPreferenceChange(m, null, null));
        return values;
    }

    /// <summary>The module's values from the server; null when they could not be read (the cache is kept then).</summary>
    private async Task<Dictionary<string, JsonElement>?> FetchAsync(string module, CancellationToken ct)
    {
        try
        {
            using var response = await httpClients.CreateClient(clientName).GetAsync($"api/preferences/{Uri.EscapeDataString(module)}", ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _serverMissing = true;
                return [];
            }
            if (!response.IsSuccessStatusCode)
            {
                Console.Error.WriteLine($"Preferences: GET api/preferences/{module} answered {(int)response.StatusCode}.");
                return null;
            }
            var list = await response.Content.ReadFromJsonAsync<PreferenceList>(Json, ct);
            return new Dictionary<string, JsonElement>(list?.Values ?? new Dictionary<string, JsonElement>(), StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or NotSupportedException or TaskCanceledException
                                      or Microsoft.AspNetCore.Components.WebAssembly.Authentication.AccessTokenNotAvailableException)
        {
            Console.Error.WriteLine($"Preferences: could not read the {module} preferences ({ex.Message}).");
            return null;
        }
    }

    /// <summary>"{user}|{tenant}", or null when signed out.</summary>
    private async Task<string?> CallerAsync()
    {
        var user = (await auth.GetAuthenticationStateAsync()).User;
        return user.Identity?.IsAuthenticated == true
            ? $"{user.FindFirst(UserInfo.UserIdClaimType)?.Value}|{user.FindFirst(UserInfo.TenantClaimType)?.Value}"
            : null;
    }

    private static bool SameValues(Dictionary<string, JsonElement> a, Dictionary<string, JsonElement> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var v) && v.GetRawText() == p.Value.GetRawText());

    /// <summary>Escapes each segment of a key, keeping its '/' (the route takes the rest of the path).</summary>
    private static string EscapeKey(string key) => string.Join('/', key.Split('/').Select(Uri.EscapeDataString));

    private sealed record PreferenceList(string? Module, Dictionary<string, JsonElement>? Values);
}
