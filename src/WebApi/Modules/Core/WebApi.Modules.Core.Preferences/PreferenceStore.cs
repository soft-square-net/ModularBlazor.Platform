using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace soft.square.net.WebApi.Modules.Core.Preferences;

/// <summary>
/// What a preference may be. The same limits as the client contract (ModularBlazor.Abstractions
/// <c>UserPreferenceLimits</c>); keep the two in step.
/// </summary>
public static partial class PreferenceRules
{
    public const int MaxValueBytes = 16 * 1024;
    public const int MaxEntries = 500;
    public const int MaxModuleLength = 64;
    public const int MaxKeyLength = 200;

    public static bool IsValidModule(string? module) => module is { Length: > 0 and <= MaxModuleLength } && ModulePattern().IsMatch(module);

    public static bool IsValidKey(string? key) => key is { Length: > 0 and <= MaxKeyLength } && KeyPattern().IsMatch(key);

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]*$")]
    private static partial Regex ModulePattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._:/-]*$")]
    private static partial Regex KeyPattern();
}

/// <summary>How a write ended.</summary>
public enum PreferenceWrite
{
    Saved,

    /// <summary>A new key past <see cref="PreferenceRules.MaxEntries"/> values: nothing was saved.</summary>
    TooMany,
}

/// <summary>
/// One user's preferences in the current tenant (the context's query filter keeps every read in the tenant; the owner
/// keeps it to the user). Nothing here takes another user: the endpoints pass the caller.
/// </summary>
public sealed class PreferenceStore(PreferencesDb db, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>The owner's values of a module, by key.</summary>
    public async Task<IReadOnlyDictionary<string, JsonElement>> ListAsync(PreferenceOwner owner, string module, CancellationToken ct)
    {
        var rows = await db.Values.AsNoTracking()
            .Where(v => v.Owner == owner.Key && v.Module == module)
            .Select(v => new { v.Key, v.Value })
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Key, r => Parse(r.Value), StringComparer.Ordinal);
    }

    /// <summary>The value, or null when unset.</summary>
    public async Task<JsonElement?> GetAsync(PreferenceOwner owner, string module, string key, CancellationToken ct)
    {
        var value = await db.Values.AsNoTracking()
            .Where(v => v.Owner == owner.Key && v.Module == module && v.Key == key)
            .Select(v => v.Value)
            .FirstOrDefaultAsync(ct);
        return value is null ? null : Parse(value);
    }

    /// <summary>Sets the value (the caller has checked its size: <see cref="PreferenceRules.MaxValueBytes"/>).</summary>
    public async Task<PreferenceWrite> SetAsync(PreferenceOwner owner, string module, string key, JsonElement value, CancellationToken ct)
    {
        var text = value.GetRawText();
        if (Encoding.UTF8.GetByteCount(text) > PreferenceRules.MaxValueBytes) throw new ArgumentException("The value is too large.", nameof(value));

        var row = await db.Values.FirstOrDefaultAsync(v => v.Owner == owner.Key && v.Module == module && v.Key == key, ct);
        if (row is null)
        {
            if (await db.Values.CountAsync(v => v.Owner == owner.Key, ct) >= PreferenceRules.MaxEntries) return PreferenceWrite.TooMany;
            row = new UserPreference { Owner = owner.Key, Module = module, Key = key, Issuer = Clip(owner.Issuer, UserPreference.MaxIssuer), Subject = Clip(owner.Subject, UserPreference.MaxSubject) };
            db.Values.Add(row);
        }

        row.Value = text;
        row.UpdatedAt = _clock.GetUtcNow();
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (db.Entry(row).State == EntityState.Added)
        {
            // The same key was added at the same moment (another tab): this write wins over it.
            db.Entry(row).State = EntityState.Detached;
            var saved = await db.Values.FirstAsync(v => v.Owner == owner.Key && v.Module == module && v.Key == key, ct);
            saved.Value = text;
            saved.UpdatedAt = _clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }

        return PreferenceWrite.Saved;
    }

    /// <summary>Removes the value; true when there was one.</summary>
    public async Task<bool> RemoveAsync(PreferenceOwner owner, string module, string key, CancellationToken ct)
    {
        var row = await db.Values.FirstOrDefaultAsync(v => v.Owner == owner.Key && v.Module == module && v.Key == key, ct);
        if (row is null) return false;
        db.Values.Remove(row);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string Clip(string value, int max) => value.Length <= max ? value : value[..max];
}
