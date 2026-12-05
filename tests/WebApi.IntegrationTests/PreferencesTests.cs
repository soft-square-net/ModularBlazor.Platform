using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace soft.square.net.WebApi.IntegrationTests;

/// <summary>
/// The "preferences" core module as the host ships it, on PostgreSQL through its migrations: the caller's own values by
/// module and key, read and written with a signed token; nobody else's; limits answered with problems.
/// </summary>
[Collection(nameof(EventsCollection))]
public sealed class PreferencesTests(EventsInfrastructure infrastructure) : IAsyncLifetime
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("preferences-tests-signing-key-0123456789-abcdef");
    private const string Issuer = "preferences-tests";

    private Replica _replica = null!;

    public async ValueTask InitializeAsync()
    {
        _replica = infrastructure.StartReplica(settings: new()
        {
            ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
        });
        await infrastructure.WaitForModulesAsync();
        await infrastructure.WaitForTableAsync("preferences.user_preferences");
    }

    public async ValueTask DisposeAsync() => await _replica.DisposeAsync();

    [Fact]
    public async Task A_user_sets_reads_lists_and_removes_their_own_values()
    {
        var ct = TestContext.Current.CancellationToken;
        using var mona = Client(NewUser());

        (await mona.PutAsync("/api/preferences/dynamicfields/form-mode:article.body", Body("\"compact\""), ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await mona.PutAsync("/api/preferences/dynamicfields/panels/left", Body("{\"width\":320}"), ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await mona.GetFromJsonAsync<string>("/api/preferences/dynamicfields/form-mode:article.body", ct)).ShouldBe("compact");
        var list = await mona.GetFromJsonAsync<JsonElement>("/api/preferences/dynamicfields", ct);
        list.GetProperty("values").GetProperty("panels/left").GetProperty("width").GetInt32().ShouldBe(320);

        (await mona.DeleteAsync("/api/preferences/dynamicfields/form-mode:article.body", ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await mona.GetAsync("/api/preferences/dynamicfields/form-mode:article.body", ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Nobody_reads_another_users_values_and_a_caller_must_be_signed_in()
    {
        var ct = TestContext.Current.CancellationToken;
        using var mona = Client(NewUser());
        using var ahmed = Client(NewUser());
        await mona.PutAsync("/api/preferences/storage/view", Body("\"grid\""), ct);

        (await ahmed.GetAsync("/api/preferences/storage/view", ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ahmed.GetFromJsonAsync<JsonElement>("/api/preferences/storage", ct)).GetProperty("values").EnumerateObject().ShouldBeEmpty();

        using var anonymous = _replica.CreateClient();
        anonymous.DefaultRequestHeaders.Add("X-Tenant", "acme");
        (await anonymous.GetAsync("/api/preferences/storage", ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Bad_names_bodies_and_large_values_are_refused()
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = Client(NewUser());

        (await client.PutAsync("/api/preferences/DynamicFields/x", Body("1"), ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PutAsync("/api/preferences/dynamicfields/x", Body("not json"), ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var large = "\"" + new string('a', 16 * 1024) + "\"";
        (await client.PutAsync("/api/preferences/dynamicfields/x", Body(large), ct)).StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    private HttpClient Client(string user)
    {
        var client = _replica.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", Token(user));
        return client;
    }

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    private static string NewUser() => "user-" + Guid.NewGuid().ToString("n");

    private static string Token(string user) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Issuer = Issuer,
        Audience = Issuer,
        Claims = new Dictionary<string, object> { ["sub"] = user, ["tenant"] = "acme" },
        Expires = DateTime.UtcNow.AddHours(1),
        SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Key), SecurityAlgorithms.HmacSha256)
    });
}
