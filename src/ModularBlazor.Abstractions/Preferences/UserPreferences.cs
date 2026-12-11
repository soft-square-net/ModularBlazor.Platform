using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace soft.square.net.ModularBlazor.Abstractions.Preferences;

/// <summary>
/// The signed-in user's own settings in the current tenant, kept on the server so they follow the user to every device:
/// the form mode an editor last chose for a field, a panel's width, a list's sort. Each value is JSON, addressed by the
/// module that owns it and a key (<c>"dynamicfields"</c> + <c>"form-mode:article.body"</c>, written
/// <c>dynamicfields:form-mode:article.body</c> in the docs).
/// <para>
/// A preference is a convenience, never a right: the UI must work with none, and nothing may trust one for access.
/// Only the user's own values can be read or written; the server takes the user from the token.
/// </para>
/// <code>
/// var mode = await Preferences.GetAsync&lt;string&gt;(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key));
/// await Preferences.SetAsync(UserPreferenceKeys.DynamicFields, UserPreferenceKeys.FormMode(field.Key), "compact");
/// </code>
/// </summary>
public interface IUserPreferences
{
    /// <summary>The value, or null when the user has not set it (or is signed out and set nothing in this session).</summary>
    /// <exception cref="ArgumentException">The module or key is not valid (<see cref="UserPreferenceLimits"/>).</exception>
    ValueTask<JsonElement?> GetAsync(string module, string key, CancellationToken cancellationToken = default);

    /// <summary>All of the user's values of a module, by key.</summary>
    ValueTask<IReadOnlyDictionary<string, JsonElement>> GetAllAsync(string module, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the value (null removes it). The new value is seen at once (<see cref="GetAsync"/>, <see cref="Changed"/>);
    /// the task completes when the server has kept it.
    /// </summary>
    /// <exception cref="ArgumentException">The module or key is not valid, or the value is larger than <see cref="UserPreferenceLimits.MaxValueBytes"/>.</exception>
    /// <exception cref="UserPreferenceException">The server refused it (too many values, acting as another user) or could not be reached.</exception>
    Task SetAsync(string module, string key, JsonElement? value, CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="SetAsync"/>, but reports a refusal as a result instead of an exception, and says whether the server
    /// kept the value. A refused value is taken back out of the memory copy (so <see cref="GetAsync"/> does not show it as
    /// if it were kept) and <see cref="Changed"/> is raised with the value that stands. Use it when the UI would otherwise
    /// say "saved" (for example while acting as another member, when the server answers 403).
    /// The default runs <see cref="SetAsync"/> and maps <see cref="UserPreferenceException"/>; an invalid module, key or value still throws
    /// <see cref="ArgumentException"/>.
    /// </summary>
    async Task<PreferenceWriteResult> TrySetAsync(string module, string key, JsonElement? value, CancellationToken cancellationToken = default)
    {
        try
        {
            await SetAsync(module, key, value, cancellationToken);
            return PreferenceWriteResult.Saved;
        }
        catch (UserPreferenceException e)
        {
            return PreferenceWriteResult.FromStatus(e.Status);
        }
    }

    /// <summary>Raised when a value changes in this session (set, removed, or reloaded for another user).</summary>
    event Action<UserPreferenceChange>? Changed;
}

/// <summary>What became of a preference write (see <see cref="IUserPreferences.TrySetAsync"/>).</summary>
public enum PreferenceWriteStatus
{
    /// <summary>The server kept the value.</summary>
    Saved,
    /// <summary>Nothing is kept on a server (signed out, or the server has no preferences module): the value lives in memory for this session only.</summary>
    MemoryOnly,
    /// <summary>Refused (403): the caller is acting as another member, and a member's settings are their own.</summary>
    ActingAsAnotherMember,
    /// <summary>Refused (409): the user already keeps the most preferences allowed.</summary>
    TooMany,
    /// <summary>Refused (413): the value is too large.</summary>
    TooLarge,
    /// <summary>The server could not be reached, or answered with another error.</summary>
    NotKept,
}

/// <summary>The outcome of <see cref="IUserPreferences.TrySetAsync"/>.</summary>
public readonly record struct PreferenceWriteResult(PreferenceWriteStatus Status, int? HttpStatus = null)
{
    public static PreferenceWriteResult Saved => new(PreferenceWriteStatus.Saved);

    /// <summary>True when the server kept the value (it follows the user to other devices).</summary>
    public bool Persisted => Status == PreferenceWriteStatus.Saved;

    /// <summary>True when the server refused or could not keep it, so the UI must not say "saved". Memory-only is not a failure.</summary>
    public bool Refused => Status is not (PreferenceWriteStatus.Saved or PreferenceWriteStatus.MemoryOnly);

    /// <summary>The result for the HTTP status of a refused write (null: no answer).</summary>
    public static PreferenceWriteResult FromStatus(int? status) => new(status switch
    {
        403 => PreferenceWriteStatus.ActingAsAnotherMember,
        409 => PreferenceWriteStatus.TooMany,
        413 => PreferenceWriteStatus.TooLarge,
        _ => PreferenceWriteStatus.NotKept,
    }, status);
}

/// <summary>A preference changed. <see cref="Key"/> is null when the whole module was reloaded (another user signed in).</summary>
public sealed record UserPreferenceChange(string Module, string? Key, JsonElement? Value);

/// <summary>The server did not keep a preference. The value stays set for this session.</summary>
public sealed class UserPreferenceException(string message, int? status = null, Exception? inner = null) : Exception(message, inner)
{
    /// <summary>The HTTP status the server answered with: 409 too many values, 403 acting as another user, 413 too large.</summary>
    public int? Status { get; } = status;
}

/// <summary>What a preference may be. The server enforces the same limits.</summary>
public static partial class UserPreferenceLimits
{
    /// <summary>The largest value, as UTF-8 JSON: 16 KiB.</summary>
    public const int MaxValueBytes = 16 * 1024;

    /// <summary>The most values one user may keep in one tenant, across modules.</summary>
    public const int MaxEntries = 500;

    public const int MaxModuleLength = 64;
    public const int MaxKeyLength = 200;

    /// <summary>A module: lower case letters, digits, '.', '-'; starts with a letter or digit ("dynamicfields", "module.storage").</summary>
    public static bool IsValidModule(string? module) => module is { Length: > 0 and <= MaxModuleLength } && ModulePattern().IsMatch(module);

    /// <summary>A key: letters, digits, '.', '_', ':', '/', '-'; starts with a letter or digit ("form-mode:article.body").</summary>
    public static bool IsValidKey(string? key) => key is { Length: > 0 and <= MaxKeyLength } && KeyPattern().IsMatch(key);

    /// <summary>Throws when the module or key is not valid.</summary>
    public static void Check(string module, string key)
    {
        if (!IsValidModule(module)) throw new ArgumentException($"'{module}' is not a preference module (lower case letters, digits, '.', '-'; at most {MaxModuleLength}).", nameof(module));
        if (!IsValidKey(key)) throw new ArgumentException($"'{key}' is not a preference key (letters, digits, '.', '_', ':', '/', '-'; at most {MaxKeyLength}).", nameof(key));
    }

    /// <summary>Throws when the value is larger than <see cref="MaxValueBytes"/>.</summary>
    public static void CheckValue(JsonElement value)
    {
        if (Encoding.UTF8.GetByteCount(value.GetRawText()) > MaxValueBytes)
            throw new ArgumentException($"A preference value may be at most {MaxValueBytes / 1024} KiB of JSON.", nameof(value));
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]*$")]
    private static partial Regex ModulePattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:/-]*$")]
    private static partial Regex KeyPattern();
}

/// <summary>The modules and keys the platform's own modules use, so callers and docs agree on them.</summary>
public static class UserPreferenceKeys
{
    /// <summary>DynamicFields' preferences.</summary>
    public const string DynamicFields = "dynamicfields";

    /// <summary>
    /// The form mode the editor last chose for a field (DynamicFields P3): module <see cref="DynamicFields"/>, key
    /// <c>form-mode:{fieldKey}</c>, value the mode's name as a JSON string.
    /// </summary>
    public static string FormMode(string fieldKey) => $"form-mode:{fieldKey}";
}

/// <summary>Typed helpers over <see cref="IUserPreferences"/> (web JSON naming).</summary>
public static class UserPreferencesExtensions
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The value in the caller's type, or default when unset or not of that shape.</summary>
    public static async ValueTask<T?> GetAsync<T>(this IUserPreferences preferences, string module, string key, CancellationToken cancellationToken = default)
    {
        if (await preferences.GetAsync(module, key, cancellationToken) is not { } value) return default;
        try { return value.Deserialize<T>(Json); }
        catch (JsonException) { return default; } // an older shape: behave as unset
    }

    /// <summary>Sets a value of any type (null removes it).</summary>
    public static Task SetAsync<T>(this IUserPreferences preferences, string module, string key, T? value, CancellationToken cancellationToken = default) =>
        preferences.SetAsync(module, key, value is null ? null : JsonSerializer.SerializeToElement(value, Json), cancellationToken);

    /// <summary>Sets a value of any type and reports the outcome (see <see cref="IUserPreferences.TrySetAsync"/>).</summary>
    public static Task<PreferenceWriteResult> TrySetAsync<T>(this IUserPreferences preferences, string module, string key, T? value, CancellationToken cancellationToken = default) =>
        preferences.TrySetAsync(module, key, value is null ? null : JsonSerializer.SerializeToElement(value, Json), cancellationToken);

    /// <summary>Removes a value.</summary>
    public static Task RemoveAsync(this IUserPreferences preferences, string module, string key, CancellationToken cancellationToken = default) =>
        preferences.SetAsync(module, key, null, cancellationToken);
}

/// <summary>
/// Preferences kept in memory only: for tests, and for a module that wants a default when no <see cref="IUserPreferences"/>
/// is registered. Applies the same limits as the server.
/// </summary>
public sealed class InMemoryUserPreferences : IUserPreferences
{
    private readonly ConcurrentDictionary<(string Module, string Key), JsonElement> _values = new();

    public ValueTask<JsonElement?> GetAsync(string module, string key, CancellationToken cancellationToken = default)
    {
        UserPreferenceLimits.Check(module, key);
        return ValueTask.FromResult<JsonElement?>(_values.TryGetValue((module, key), out var value) ? value : null);
    }

    public ValueTask<IReadOnlyDictionary<string, JsonElement>> GetAllAsync(string module, CancellationToken cancellationToken = default)
    {
        if (!UserPreferenceLimits.IsValidModule(module)) throw new ArgumentException($"'{module}' is not a preference module.", nameof(module));
        IReadOnlyDictionary<string, JsonElement> all = _values.Where(p => p.Key.Module == module).ToDictionary(p => p.Key.Key, p => p.Value);
        return ValueTask.FromResult(all);
    }

    public Task SetAsync(string module, string key, JsonElement? value, CancellationToken cancellationToken = default)
    {
        UserPreferenceLimits.Check(module, key);
        if (value is { } v)
        {
            UserPreferenceLimits.CheckValue(v);
            if (!_values.ContainsKey((module, key)) && _values.Count >= UserPreferenceLimits.MaxEntries)
                throw new UserPreferenceException($"At most {UserPreferenceLimits.MaxEntries} preferences can be kept.", 409);
            _values[(module, key)] = v.Clone();
        }
        else _values.TryRemove((module, key), out _);
        Changed?.Invoke(new UserPreferenceChange(module, key, value));
        return Task.CompletedTask;
    }

    public async Task<PreferenceWriteResult> TrySetAsync(string module, string key, JsonElement? value, CancellationToken cancellationToken = default)
    {
        try
        {
            await SetAsync(module, key, value, cancellationToken);
            return new PreferenceWriteResult(PreferenceWriteStatus.MemoryOnly); // nothing is kept on a server
        }
        catch (UserPreferenceException e)
        {
            return PreferenceWriteResult.FromStatus(e.Status);
        }
    }

    public event Action<UserPreferenceChange>? Changed;
}
