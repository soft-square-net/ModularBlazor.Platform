namespace soft.square.net.WebApi.Contracts.Security;

/// <summary>
/// What a secret belongs to. A value protected for one scope cannot be unprotected under another, so a ciphertext copied
/// to another tenant, purpose or subject is useless there.
/// </summary>
/// <param name="Purpose">What the secret is for, owned by the module: <c>soft.square.net.Storage.ConnectionSecrets.v1</c>.</param>
/// <param name="TenantId">The tenant the secret belongs to.</param>
/// <param name="Subject">The thing inside the tenant it belongs to (a connection id, a provider id), or null.</param>
public sealed record SecretScope(string Purpose, string TenantId, string? Subject = null);

/// <summary>
/// Protects secrets a module keeps in its own database (provider API keys, storage keys): the module saves the returned
/// text, never the secret. Secrets are <em>write-only</em>: a module takes one in, protects it, and unprotects it only to
/// use it (to call the provider). No endpoint, event, log line or export may carry the plain value or return it to a caller;
/// show "has a value" and the last characters of a key id instead.
/// </summary>
/// <serves>Ai provider keys, Storage connections that hold an access key, any module that calls a service with a stored key.</serves>
/// <note>The default implementation uses ASP.NET Data Protection with the host's persisted key ring (<c>DataProtection:*</c>
/// settings). Every replica must share that key ring, or a value protected by one replica cannot be read by another and
/// every saved secret is lost when the key ring is lost.</note>
public interface ISecretProtector
{
    /// <summary>Protects <paramref name="secret"/> for <paramref name="scope"/>; the result is safe to store in the database.</summary>
    string Protect(SecretScope scope, string secret);

    /// <summary>
    /// The secret, for the module's own use only (a call to the provider). Throws
    /// <see cref="System.Security.Cryptography.CryptographicException"/> when the value was protected for another scope or
    /// the key ring no longer holds its key.
    /// </summary>
    string Unprotect(SecretScope scope, string protectedValue);

    /// <summary>Like <see cref="Unprotect"/>, but false instead of an exception.</summary>
    bool TryUnprotect(SecretScope scope, string protectedValue, out string? secret);
}

/// <summary>
/// Keeps a secret somewhere and hands back a reference to save in its place. The default keeps the protected value inside
/// the reference (see <see cref="ISecretProtector"/>); a deployment can register a vault (AWS Secrets Manager, HashiCorp
/// Vault, Azure Key Vault) that keeps the value outside the database, and the module's code does not change. Write-only,
/// like <see cref="ISecretProtector"/>: <see cref="RevealAsync"/> is for the module's own use, never for an API.
/// </summary>
public interface ISecretVault
{
    /// <summary>Stores <paramref name="secret"/> and returns the reference to save (opaque; vault references start with their vault's name).</summary>
    Task<string> StoreAsync(SecretScope scope, string secret, CancellationToken ct);

    /// <summary>The secret behind <paramref name="reference"/>, for the module's own use only.</summary>
    Task<string> RevealAsync(SecretScope scope, string reference, CancellationToken ct);

    /// <summary>Forgets the secret behind <paramref name="reference"/> (a replaced or deleted key). Unknown references are ignored.</summary>
    Task DeleteAsync(SecretScope scope, string reference, CancellationToken ct);
}
