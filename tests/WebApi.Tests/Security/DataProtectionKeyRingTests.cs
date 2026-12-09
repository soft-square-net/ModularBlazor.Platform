using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Security;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>The persisted key ring, <see cref="ISecretProtector"/> and the default <see cref="ISecretVault"/>.</summary>
public sealed class DataProtectionKeyRingTests : IDisposable
{
    private readonly string _keys = Path.Combine(Path.GetTempPath(), "mb-dp-" + Guid.NewGuid().ToString("N"));
    private static readonly SecretScope Scope = new("soft.square.net.Test.Secrets.v1", "acme", "conn-1");

    public void Dispose()
    {
        if (Directory.Exists(_keys)) Directory.Delete(_keys, true);
    }

    private ServiceProvider Start(string? keysPath = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["DataProtection:KeysPath"] = keysPath ?? _keys
        }).Build();
        var services = new ServiceCollection().AddLogging();
        services.AddPlatformDataProtection(configuration, new FakeEnvironment());
        return services.BuildServiceProvider();
    }

    [Fact]
    public void A_secret_protected_before_a_restart_is_read_after_it()
    {
        string protectedValue;
        using (var first = Start())
        {
            protectedValue = first.GetRequiredService<ISecretProtector>().Protect(Scope, "AKIA-example-secret");
            protectedValue.ShouldNotContain("AKIA-example-secret");
        }
        Directory.GetFiles(_keys, "key-*.xml").ShouldNotBeEmpty();

        using var second = Start(); // a new provider: the key ring comes from the directory
        second.GetRequiredService<ISecretProtector>().Unprotect(Scope, protectedValue).ShouldBe("AKIA-example-secret");
    }

    [Fact]
    public void Without_the_key_ring_the_secret_is_lost()
    {
        string protectedValue;
        using (var first = Start()) protectedValue = first.GetRequiredService<ISecretProtector>().Protect(Scope, "secret");

        using var elsewhere = Start(Path.Combine(_keys, "other"));
        elsewhere.GetRequiredService<ISecretProtector>().TryUnprotect(Scope, protectedValue, out _).ShouldBeFalse();
    }

    [Fact]
    public void A_secret_is_bound_to_its_purpose_tenant_and_subject()
    {
        using var provider = Start();
        var protector = provider.GetRequiredService<ISecretProtector>();
        var value = protector.Protect(Scope, "secret");

        protector.TryUnprotect(Scope with { TenantId = "beta" }, value, out _).ShouldBeFalse();
        protector.TryUnprotect(Scope with { Subject = "conn-2" }, value, out _).ShouldBeFalse();
        protector.TryUnprotect(Scope with { Purpose = "other" }, value, out _).ShouldBeFalse();
        protector.TryUnprotect(Scope, value, out var secret).ShouldBeTrue();
        secret.ShouldBe("secret");
        Should.Throw<CryptographicException>(() => protector.Unprotect(Scope with { TenantId = "beta" }, value));
    }

    [Fact]
    public async Task The_default_vault_keeps_a_reference_that_reveals_only_to_the_same_scope()
    {
        using var provider = Start();
        var vault = provider.GetRequiredService<ISecretVault>();

        var reference = await vault.StoreAsync(Scope, "secret", TestContext.Current.CancellationToken);

        reference.ShouldNotContain("secret");
        (await vault.RevealAsync(Scope, reference, TestContext.Current.CancellationToken)).ShouldBe("secret");
        await Should.ThrowAsync<CryptographicException>(() => vault.RevealAsync(Scope with { TenantId = "beta" }, reference, TestContext.Current.CancellationToken));
        await vault.DeleteAsync(Scope, reference, TestContext.Current.CancellationToken);
    }

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
