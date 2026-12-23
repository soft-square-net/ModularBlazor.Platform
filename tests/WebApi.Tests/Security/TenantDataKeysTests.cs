using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Security;

namespace soft.square.net.WebApi.Tests.Security;

public sealed class TenantDataKeysTests
{
    private static ITenantDataKeys Keys() =>
        new ServiceCollection().AddDataProtection().Services
            .AddSingleton<ISecretProtector, DataProtectionSecretProtector>()
            .AddSingleton<ITenantDataKeys, DataProtectionTenantDataKeys>()
            .BuildServiceProvider().GetRequiredService<ITenantDataKeys>();

    [Fact]
    public void A_wrapped_key_opens_only_for_its_purpose_tenant_and_version()
    {
        var keys = Keys();
        var wrapped = keys.CreateWrapped("chat", "acme", 1);

        keys.Unwrap("chat", "acme", 1, wrapped).Length.ShouldBe(32);
        Should.Throw<CryptographicException>(() => keys.Unwrap("chat", "globex", 1, wrapped));
        Should.Throw<CryptographicException>(() => keys.Unwrap("chat", "acme", 2, wrapped));
        Should.Throw<CryptographicException>(() => keys.Unwrap("storage", "acme", 1, wrapped));
    }

    [Fact]
    public void Every_wrapped_key_is_different_and_the_wrapped_text_does_not_hold_the_key()
    {
        var keys = Keys();
        var (a, b) = (keys.CreateWrapped("chat", "acme", 1), keys.CreateWrapped("chat", "acme", 1));
        a.ShouldNotBe(b);
        keys.Unwrap("chat", "acme", 1, a).ShouldNotBe(keys.Unwrap("chat", "acme", 1, b));
    }

    [Fact]
    public void A_sealed_text_opens_with_its_key_and_associated_data_only()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var sealedText = TenantDataCipher.Seal(key, 3, "مرحبا بالعالم", "acme/chat-1");

        TenantDataCipher.IsSealed(sealedText).ShouldBeTrue();
        TenantDataCipher.VersionOf(sealedText).ShouldBe(3);
        sealedText.ShouldNotContain("مرحبا");
        TenantDataCipher.Open(_ => key, sealedText, "acme/chat-1").ShouldBe("مرحبا بالعالم");
        Should.Throw<CryptographicException>(() => TenantDataCipher.Open(_ => key, sealedText, "acme/chat-2"));
        Should.Throw<CryptographicException>(() => TenantDataCipher.Open(_ => RandomNumberGenerator.GetBytes(32), sealedText, "acme/chat-1"));
    }

    [Fact]
    public void Clear_text_and_empty_text_pass_through()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        TenantDataCipher.Open(_ => key, "hello", "x").ShouldBe("hello");
        TenantDataCipher.Open(_ => key, "v1.not.sealed!", "x").ShouldBe("v1.not.sealed!");
        TenantDataCipher.Seal(key, 1, "", "x").ShouldBe("");
        TenantDataCipher.IsSealed("").ShouldBeFalse();
        TenantDataCipher.VersionOf("hello").ShouldBeNull();
    }

    [Fact]
    public void The_same_text_seals_differently_each_time()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        TenantDataCipher.Seal(key, 1, "same", "x").ShouldNotBe(TenantDataCipher.Seal(key, 1, "same", "x"));
    }
}
