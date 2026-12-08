using System.Security.Cryptography;
using System.Text;
using Microsoft.JSInterop;
using soft.square.net.ModularBlazor.BlzWebClient.Services;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// The module cache's SHA-256: the browser computes it (moduleCache.sha256, native SubtleCrypto) because the managed
/// one runs interpreted in WebAssembly (seconds per page load for a large module); the managed one only when the
/// browser cannot.
/// </summary>
public sealed class ModuleCacheTests
{
    private static readonly byte[] Bytes = Encoding.UTF8.GetBytes("MZ module image");
    private static readonly string Hex = Convert.ToHexStringLower(SHA256.HashData(Bytes));

    [Fact]
    public async Task The_browser_hashes_the_bytes()
    {
        var js = new FakeJs { Answer = _ => "AB" + new string('c', 62) };
        var cache = new ModuleCache(js);

        (await cache.Sha256Async(Bytes)).ShouldBe("ab" + new string('c', 62));
        js.Calls.ShouldBe(["moduleCache.sha256"]);
        js.Sent.ShouldBeSameAs(Bytes);
    }

    [Theory]
    [InlineData("null")]      // no SubtleCrypto (insecure context)
    [InlineData("throws")]    // an older moduleCache.js without sha256
    [InlineData("garbage")]   // not a SHA-256
    public async Task Without_the_browser_it_hashes_itself(string browser)
    {
        var js = new FakeJs
        {
            Answer = _ => browser switch
            {
                "null" => null,
                "throws" => throw new JSException("moduleCache.sha256 is not a function"),
                _ => "not-a-hash",
            },
        };
        var cache = new ModuleCache(js);

        (await cache.Sha256Async(Bytes)).ShouldBe(Hex);
    }

    [Fact]
    public async Task A_match_ignores_case_and_spaces_and_a_mismatch_is_reported()
    {
        var cache = new ModuleCache(new FakeJs { Answer = bytes => Convert.ToHexStringLower(SHA256.HashData((byte[])bytes)) });

        (await cache.Sha256MatchesAsync(Bytes, " " + Hex.ToUpperInvariant() + " ")).ShouldBeTrue();
        (await cache.Sha256MatchesAsync(Encoding.UTF8.GetBytes("tampered"), Hex)).ShouldBeFalse();
    }

    private sealed class FakeJs : IJSRuntime
    {
        public Func<object, string?> Answer { get; init; } = _ => null;
        public List<string> Calls { get; } = [];
        public object? Sent { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Calls.Add(identifier);
            Sent = args?[0];
            return ValueTask.FromResult((TValue)(object?)Answer(args![0]!)!);
        }
    }
}
