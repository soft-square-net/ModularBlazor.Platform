using System.Security.Cryptography;
using Microsoft.JSInterop;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services;

/// <summary>
/// Persistent cache for module files and the core manifest (browser Cache Storage, see wwwroot/moduleCache.js).
/// Best effort: every failure reads as a cache miss.
/// </summary>
public sealed class ModuleCache(IJSRuntime js)
{
  public async Task<byte[]?> GetAsync(string key)
  {
    try { return await js.InvokeAsync<byte[]?>("moduleCache.get", key); }
    catch (JSException) { return null; }
  }

  public async Task PutAsync(string key, byte[] bytes)
  {
    try { await js.InvokeVoidAsync("moduleCache.put", key, bytes); }
    catch (JSException) { /* not cached */ }
  }

  public async Task RemovePrefixAsync(string prefix)
  {
    try { await js.InvokeVoidAsync("moduleCache.removePrefix", prefix); }
    catch (JSException) { }
  }

  /// <summary>
  /// The SHA-256 of <paramref name="bytes"/> as lowercase hex. The browser computes it (SubtleCrypto, native code):
  /// in WebAssembly the managed SHA-256 runs interpreted, about 5 s for the 7 MB MudTail assembly on every page load.
  /// Falls back to the managed one where the browser cannot (no SubtleCrypto: an insecure context, or not a browser).
  /// </summary>
  public async Task<string> Sha256Async(byte[] bytes)
  {
    try
    {
      if (await js.InvokeAsync<string?>("moduleCache.sha256", bytes) is { Length: 64 } hex) return hex.ToLowerInvariant();
    }
    catch (Exception e) when (e is JSException or InvalidOperationException or NotSupportedException) { }
    return Convert.ToHexStringLower(SHA256.HashData(bytes));
  }

  /// <summary>Whether <paramref name="bytes"/> have the SHA-256 <paramref name="expected"/> (hex, any case).</summary>
  public async Task<bool> Sha256MatchesAsync(byte[] bytes, string expected) =>
      string.Equals(await Sha256Async(bytes), expected.Trim(), StringComparison.OrdinalIgnoreCase);
}
