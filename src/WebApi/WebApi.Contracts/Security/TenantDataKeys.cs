using System.Security.Cryptography;
using System.Text;

namespace soft.square.net.WebApi.Contracts.Security;

/// <summary>
/// Per-tenant data keys for encrypting a module's own data at rest (envelope encryption). The platform makes and
/// unwraps keys; the <em>module</em> keeps the wrapped key in its own tenant database, next to the data, so a backup of
/// that database holds data a thief cannot read: the wrapping key lives in the host's key ring
/// (<see cref="ISecretProtector"/>), never in the database.
/// </summary>
/// <serves>Chat messages today; any module that keeps sensitive text (Storage notes, Ai prompts).</serves>
/// <note>Rotation is a new <c>version</c>: the module makes and stores another wrapped key, writes new values with it, and keeps
/// old versions to read old values. Losing the host key ring makes every wrapped key, and so every value, unreadable.
/// Back it up separately from the database. This protects against a stolen dump or backup, not against the host operator.</note>
public interface ITenantDataKeys
{
    /// <summary>A new random 256-bit data key, wrapped for <paramref name="purpose"/>, <paramref name="tenantId"/> and <paramref name="version"/>. Save the result; the key itself is not returned.</summary>
    string CreateWrapped(string purpose, string tenantId, int version);

    /// <summary>The data key inside <paramref name="wrapped"/>. Throws <see cref="CryptographicException"/> for another purpose, tenant or version, or when the key ring no longer holds the wrapping key.</summary>
    byte[] Unwrap(string purpose, string tenantId, int version, string wrapped);
}

/// <summary>
/// Seals text under a data key: <c>v{version}.{nonce}.{ciphertext}</c> (AES-256-GCM, base64url). The associated data (the
/// tenant, the conversation, the row id: whatever the value belongs to) is authenticated, so a value copied to another row
/// or tenant fails to open. A text without the <c>v{n}.</c> prefix is clear text written before encryption was switched on.
/// </summary>
public static class TenantDataCipher
{
    private const int NonceSize = 12, TagSize = 16;

    /// <summary>True when <paramref name="text"/> looks like a sealed value (<c>v{digits}.</c> prefix and three parts).</summary>
    public static bool IsSealed(string? text) => TryParse(text, out _, out _, out _);

    /// <summary>The key version a sealed value was written with; null for clear text.</summary>
    public static int? VersionOf(string? text) => TryParse(text, out var v, out _, out _) ? v : null;

    public static string Seal(byte[] key, int version, string plaintext, string associatedData)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        if (plaintext.Length == 0) return plaintext; // an erased value stays empty: nothing to protect
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var data = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[data.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(key, TagSize)) aes.Encrypt(nonce, data, cipher, tag, Encoding.UTF8.GetBytes(associatedData));
        var body = new byte[cipher.Length + TagSize];
        cipher.CopyTo(body, 0);
        tag.CopyTo(body, cipher.Length);
        return $"v{version}.{B64(nonce)}.{B64(body)}";
    }

    /// <summary>The clear text of a sealed value, or <paramref name="text"/> itself when it is not sealed.</summary>
    public static string Open(Func<int, byte[]> keyOf, string text, string associatedData)
    {
        if (!TryParse(text, out var version, out var nonce, out var body)) return text;
        if (body.Length < TagSize) throw new CryptographicException("The sealed value is too short.");
        var cipher = body.AsSpan(0, body.Length - TagSize);
        var tag = body.AsSpan(body.Length - TagSize);
        var plain = new byte[cipher.Length];
        using (var aes = new AesGcm(keyOf(version), TagSize)) aes.Decrypt(nonce, cipher, tag, plain, Encoding.UTF8.GetBytes(associatedData));
        return Encoding.UTF8.GetString(plain);
    }

    private static bool TryParse(string? text, out int version, out byte[] nonce, out byte[] body)
    {
        (version, nonce, body) = (0, [], []);
        if (text is not { Length: > 4 } || text[0] != 'v') return false;
        var parts = text.Split('.');
        if (parts.Length != 3 || !int.TryParse(parts[0].AsSpan(1), out version) || version < 0) return false;
        try { (nonce, body) = (FromB64(parts[1]), FromB64(parts[2])); }
        catch (FormatException) { return false; }
        return nonce.Length == NonceSize;
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromB64(string s)
    {
        var t = s.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(t.PadRight(t.Length + (4 - t.Length % 4) % 4, '='));
    }
}
