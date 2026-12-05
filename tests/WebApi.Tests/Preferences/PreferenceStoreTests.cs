using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Core.Preferences;

namespace soft.square.net.WebApi.Tests.Preferences;

/// <summary>
/// The "preferences" core module's store: values by module and key, one user's only, one tenant's only, at most 500 per
/// user, and its endpoints' reading of the owner and the body.
/// </summary>
public sealed class PreferenceStoreTests : IAsyncLifetime
{
    private static readonly TenantInfo Acme = new("acme", "Acme", TenantStatus.Active, [], "tenant-data", "acme");
    private static readonly TenantInfo Globex = new("globex", "Globex", TenantStatus.Active, [], "tenant-data", "globex");
    private static readonly PreferenceOwner Mona = new("https://id.test", "mona");
    private static readonly PreferenceOwner Ahmed = new("https://id.test", "ahmed");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync();
        await using var db = Db(Acme);
        await db.Database.EnsureCreatedAsync();
    }

    public async ValueTask DisposeAsync() => await _connection.DisposeAsync();

    [Fact]
    public async Task A_value_is_kept_listed_replaced_and_removed()
    {
        var store = Store(Acme);
        var ct = TestContext.Current.CancellationToken;

        (await store.SetAsync(Mona, "dynamicfields", "form-mode:article.body", Json("\"compact\""), ct)).ShouldBe(PreferenceWrite.Saved);
        (await store.SetAsync(Mona, "dynamicfields", "form-mode:article.body", Json("{\"mode\":\"full\"}"), ct)).ShouldBe(PreferenceWrite.Saved);
        await store.SetAsync(Mona, "storage", "view", Json("\"grid\""), ct);

        (await store.GetAsync(Mona, "dynamicfields", "form-mode:article.body", ct))!.Value.GetProperty("mode").GetString().ShouldBe("full");
        (await store.ListAsync(Mona, "dynamicfields", ct)).Keys.ShouldBe(["form-mode:article.body"]);

        (await store.RemoveAsync(Mona, "dynamicfields", "form-mode:article.body", ct)).ShouldBeTrue();
        (await store.RemoveAsync(Mona, "dynamicfields", "form-mode:article.body", ct)).ShouldBeFalse();
        (await store.GetAsync(Mona, "dynamicfields", "form-mode:article.body", ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Nobody_reads_another_users_or_another_tenants_values()
    {
        var ct = TestContext.Current.CancellationToken;
        await Store(Acme).SetAsync(Mona, "dynamicfields", "k", Json("1"), ct);

        (await Store(Acme).GetAsync(Ahmed, "dynamicfields", "k", ct)).ShouldBeNull();
        (await Store(Acme).ListAsync(Ahmed, "dynamicfields", ct)).ShouldBeEmpty();
        (await Store(Globex).GetAsync(Mona, "dynamicfields", "k", ct)).ShouldBeNull(); // same person, other tenant
        (await Store(Acme).GetAsync(new PreferenceOwner("https://other-issuer", "mona"), "dynamicfields", "k", ct)).ShouldBeNull();
    }

    [Fact]
    public async Task A_user_keeps_at_most_500_values_but_may_still_replace_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var db = Db(Acme))
        {
            for (var i = 0; i < PreferenceRules.MaxEntries; i++)
                db.Values.Add(new UserPreference { Owner = Mona.Key, Module = "m", Key = $"k{i}", Issuer = Mona.Issuer, Subject = Mona.Subject, Value = "1" });
            await db.SaveChangesAsync(ct);
        }

        (await Store(Acme).SetAsync(Mona, "m", "one-more", Json("1"), ct)).ShouldBe(PreferenceWrite.TooMany);
        (await Store(Acme).SetAsync(Mona, "m", "k3", Json("2"), ct)).ShouldBe(PreferenceWrite.Saved);
        (await Store(Acme).SetAsync(Ahmed, "m", "k3", Json("2"), ct)).ShouldBe(PreferenceWrite.Saved); // per user
    }

    [Theory]
    [InlineData("dynamicfields", true)]
    [InlineData("module.storage", true)]
    [InlineData("DynamicFields", false)]
    [InlineData("-x", false)]
    [InlineData("", false)]
    public void Module_names_are_lower_case(string module, bool valid) => PreferenceRules.IsValidModule(module).ShouldBe(valid);

    [Theory]
    [InlineData("form-mode:article.body", true)]
    [InlineData("panels/left_width", true)]
    [InlineData("a b", false)]
    [InlineData("/x", false)]
    [InlineData("x?y", false)]
    public void Keys_are_letters_digits_and_a_few_marks(string key, bool valid) => PreferenceRules.IsValidKey(key).ShouldBe(valid);

    [Fact]
    public void The_owner_is_the_tokens_issuer_and_subject()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "mona"), new Claim("iss", "https://id.test")], "Bearer"));
        PreferencesEndpoints.Owner(user).ShouldBe(Mona);
        PreferencesEndpoints.Owner(user)!.Key.ShouldBe(Mona.Key);
        PreferencesEndpoints.Owner(new ClaimsPrincipal(new ClaimsIdentity())).ShouldBeNull();
        Mona.Key.Length.ShouldBe(64);
        Mona.Key.ShouldNotBe(Ahmed.Key);
    }

    [Fact]
    public async Task The_body_must_be_one_json_value_of_at_most_16_KiB()
    {
        var ct = TestContext.Current.CancellationToken;
        (await PreferencesEndpoints.ReadValueAsync(Request("{\"a\":[1,2]}"), ct)).Problem.ShouldBeNull();
        (await PreferencesEndpoints.ReadValueAsync(Request("not json"), ct)).Problem.ShouldNotBeNull();
        var large = "\"" + new string('a', PreferenceRules.MaxValueBytes) + "\"";
        var (_, problem) = await PreferencesEndpoints.ReadValueAsync(Request(large, sendLength: false), ct);
        problem.ShouldBeAssignableTo<IStatusCodeHttpResult>()!.StatusCode.ShouldBe(StatusCodes.Status413PayloadTooLarge);
    }

    private static HttpRequest Request(string body, bool sendLength = true)
    {
        var context = new DefaultHttpContext();
        var bytes = Encoding.UTF8.GetBytes(body);
        context.Request.Body = new MemoryStream(bytes);
        if (sendLength) context.Request.ContentLength = bytes.Length;
        return context.Request;
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private PreferencesDb Db(TenantInfo tenant) =>
        new(new DbContextOptionsBuilder<PreferencesDb>().UseSqlite(_connection).Options, new FixedTenant(tenant));

    private PreferenceStore Store(TenantInfo tenant) => new(Db(tenant));

    private sealed class FixedTenant(TenantInfo tenant) : ITenantContext
    {
        public TenantInfo? Tenant => tenant;
        public string? ResolvedBy => "test";
    }
}
