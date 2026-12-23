using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Security;

/// <summary>The <c>DataProtection</c> settings: where the host keeps its key ring.</summary>
public sealed class PlatformDataProtectionOptions
{
    public const string Section = "DataProtection";

    /// <summary>The name that keys protected values to this platform; every replica and host must use the same one.</summary>
    public string ApplicationName { get; set; } = "modularblazor";

    /// <summary>
    /// Directory that holds the key ring (<c>key-*.xml</c>). For several hosts or replicas it must be shared (a mounted
    /// volume). Default: <c>ModularBlazor/DataProtection-Keys</c> under the user's local application data, which is fine for
    /// one machine in development and is lost in a container that does not mount it (the host warns outside Development).
    /// </summary>
    public string? KeysPath { get; set; }

    /// <summary>An optional <c>.pfx</c> that encrypts the key ring at rest (with <see cref="CertificatePassword"/>).</summary>
    public string? CertificatePath { get; set; }

    public string? CertificatePassword { get; set; }
}

public static class DataProtectionHostExtensions
{
    /// <summary>
    /// A persisted Data Protection key ring (settings <c>DataProtection:*</c>), <see cref="ISecretProtector"/> and the default
    /// <see cref="ISecretVault"/>. Without a persisted key ring every restart in a container loses the keys, and with them
    /// every secret protected before (provider keys, storage keys, download tickets). Register a store of your own
    /// (<c>IXmlRepository</c>, for example a database or Redis) before this call to replace the file system.
    /// </summary>
    public static IHostApplicationBuilder AddPlatformDataProtection(this IHostApplicationBuilder builder)
    {
        builder.Services.AddPlatformDataProtection(builder.Configuration, builder.Environment);
        return builder;
    }

    public static IServiceCollection AddPlatformDataProtection(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var options = configuration.GetSection(PlatformDataProtectionOptions.Section).Get<PlatformDataProtectionOptions>() ?? new();
        var builder = services.AddDataProtection().SetApplicationName(options.ApplicationName);

        var path = options.KeysPath;
        var configured = !string.IsNullOrWhiteSpace(path);
        if (!configured)
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            path = string.IsNullOrEmpty(local) ? null : Path.Combine(local, "ModularBlazor", "DataProtection-Keys");
        }
        if (path is not null)
        {
            builder.PersistKeysToFileSystem(new DirectoryInfo(path));
            if (!configured && !environment.IsDevelopment())
                services.AddSingleton(new DataProtectionWarning($"{PlatformDataProtectionOptions.Section}:KeysPath is not set: the key ring is kept in '{path}'. Set it to a shared, persisted directory when there is more than one host or replica, or the host runs in a container."));
        }
        else if (!environment.IsDevelopment())
            services.AddSingleton(new DataProtectionWarning($"{PlatformDataProtectionOptions.Section}:KeysPath is not set and the host has no profile folder: keys are not persisted, and every restart loses the secrets protected before."));

        if (!string.IsNullOrWhiteSpace(options.CertificatePath))
            builder.ProtectKeysWithCertificate(X509CertificateLoader.LoadPkcs12FromFile(options.CertificatePath, options.CertificatePassword));

        services.TryAddSingleton<ISecretProtector, DataProtectionSecretProtector>();
        services.TryAddSingleton<ISecretVault, DataProtectionSecretVault>();
        services.TryAddSingleton<ITenantDataKeys, DataProtectionTenantDataKeys>();
        services.AddHostedService<DataProtectionWarningLogger>();
        return services;
    }
}

internal sealed record DataProtectionWarning(string Message);

internal sealed class DataProtectionWarningLogger(IEnumerable<DataProtectionWarning> warnings, ILogger<DataProtectionWarningLogger> log) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (var warning in warnings) log.LogWarning("{Warning}", warning.Message);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Data Protection under the purpose chain (platform secrets, the scope's purpose, tenant and subject).</summary>
internal sealed class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    private const string Root = "soft.square.net.Secrets.v1";

    public string Protect(SecretScope scope, string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        return For(scope).Protect(secret);
    }

    public string Unprotect(SecretScope scope, string protectedValue) => For(scope).Unprotect(protectedValue);

    public bool TryUnprotect(SecretScope scope, string protectedValue, out string? secret)
    {
        try { secret = For(scope).Unprotect(protectedValue); return true; }
        catch (CryptographicException) { secret = null; return false; }
    }

    private IDataProtector For(SecretScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope.Purpose);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope.TenantId);
        return scope.Subject is { Length: > 0 } subject
            ? provider.CreateProtector(Root, scope.Purpose, scope.TenantId, subject)
            : provider.CreateProtector(Root, scope.Purpose, scope.TenantId);
    }
}

/// <summary>Data keys wrapped by <see cref="ISecretProtector"/>: purpose, tenant and version are the scope, so a wrapped key cannot be opened for another.</summary>
internal sealed class DataProtectionTenantDataKeys(ISecretProtector protector) : ITenantDataKeys
{
    private const string Root = "soft.square.net.TenantDataKeys.v1";

    public string CreateWrapped(string purpose, string tenantId, int version) =>
        protector.Protect(Scope(purpose, tenantId, version), Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    public byte[] Unwrap(string purpose, string tenantId, int version, string wrapped) =>
        Convert.FromBase64String(protector.Unprotect(Scope(purpose, tenantId, version), wrapped));

    private static SecretScope Scope(string purpose, string tenantId, int version) =>
        new($"{Root}.{purpose}", tenantId, "v" + version);
}

/// <summary>The default vault: the reference is the protected value itself (<c>dp:</c> + ciphertext), kept by the caller.</summary>
internal sealed class DataProtectionSecretVault(ISecretProtector protector) : ISecretVault
{
    private const string Prefix = "dp:";

    public Task<string> StoreAsync(SecretScope scope, string secret, CancellationToken ct) =>
        Task.FromResult(Prefix + protector.Protect(scope, secret));

    public Task<string> RevealAsync(SecretScope scope, string reference, CancellationToken ct) =>
        reference.StartsWith(Prefix, StringComparison.Ordinal)
            ? Task.FromResult(protector.Unprotect(scope, reference[Prefix.Length..]))
            : throw new InvalidOperationException("This reference was not stored by the default secret vault.");

    public Task DeleteAsync(SecretScope scope, string reference, CancellationToken ct) => Task.CompletedTask;
}
