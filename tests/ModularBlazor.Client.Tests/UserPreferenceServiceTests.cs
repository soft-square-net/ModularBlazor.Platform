using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using soft.square.net.ModularBlazor.Abstractions.Preferences;
using soft.square.net.ModularBlazor.BlzWebClient.Services;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// The host's IUserPreferences: one GET per module, served from memory, fetched again after five minutes or for another
/// user; writes seen at once, then sent; memory only when signed out or without the server module.
/// </summary>
public sealed class UserPreferenceServiceTests
{
    private const string Module = UserPreferenceKeys.DynamicFields;
    private static readonly string FormMode = UserPreferenceKeys.FormMode("article.body");

    [Fact]
    public async Task A_module_is_fetched_once_and_served_from_memory()
    {
        var server = new FakeServer();
        server.Values["dynamicfields"] = new() { [FormMode] = "\"compact\"" };
        var (service, _) = Create(server);

        (await service.GetAsync<string>(Module, FormMode)).ShouldBe("compact");
        (await service.GetAsync(Module, UserPreferenceKeys.FormMode("other"))).ShouldBeNull();
        (await service.GetAllAsync(Module)).Keys.ShouldBe([FormMode]);

        server.Requests.ShouldBe(["GET api/preferences/dynamicfields"]);
    }

    [Fact]
    public async Task A_write_is_seen_at_once_and_sent_and_a_null_removes_it()
    {
        var server = new FakeServer();
        var (service, _) = Create(server);
        var changes = new List<UserPreferenceChange>();
        service.Changed += changes.Add;

        await service.SetAsync(Module, "form-mode:a/b", "full");
        (await service.GetAsync<string>(Module, "form-mode:a/b")).ShouldBe("full");
        server.Requests.Last().ShouldBe("PUT api/preferences/dynamicfields/form-mode%3Aa/b \"full\"");
        changes.Single().Key.ShouldBe("form-mode:a/b");

        await service.RemoveAsync(Module, "form-mode:a/b");
        (await service.GetAsync(Module, "form-mode:a/b")).ShouldBeNull();
        server.Requests.Last().ShouldBe("DELETE api/preferences/dynamicfields/form-mode%3Aa/b");
    }

    [Fact]
    public async Task Values_are_fetched_again_after_five_minutes_and_a_change_from_another_device_is_announced()
    {
        var server = new FakeServer();
        server.Values["dynamicfields"] = new() { [FormMode] = "\"compact\"" };
        var now = DateTimeOffset.UtcNow;
        var (service, _) = Create(server, () => now);
        var changes = new List<UserPreferenceChange>();
        service.Changed += changes.Add;

        await service.GetAsync(Module, FormMode);
        server.Values["dynamicfields"][FormMode] = "\"full\"";
        now += TimeSpan.FromMinutes(4);
        (await service.GetAsync<string>(Module, FormMode)).ShouldBe("compact");
        now += TimeSpan.FromMinutes(2);
        (await service.GetAsync<string>(Module, FormMode)).ShouldBe("full");

        server.Requests.Count(r => r.StartsWith("GET")).ShouldBe(2);
        changes.ShouldHaveSingleItem().Key.ShouldBeNull(); // the module was reloaded
    }

    [Fact]
    public async Task Another_user_gets_their_own_values()
    {
        var server = new FakeServer();
        server.Values["dynamicfields"] = new() { [FormMode] = "\"compact\"" };
        var (service, auth) = Create(server);

        (await service.GetAsync<string>(Module, FormMode)).ShouldBe("compact");
        server.Values["dynamicfields"] = [];
        auth.SignIn("someone-else", "acme");
        (await service.GetAsync(Module, FormMode)).ShouldBeNull();
        server.Requests.Count(r => r.StartsWith("GET")).ShouldBe(2);
    }

    [Fact]
    public async Task Signed_out_values_live_in_memory_only()
    {
        var server = new FakeServer();
        var (service, auth) = Create(server);
        auth.SignOut();

        await service.SetAsync(Module, FormMode, "compact");
        (await service.GetAsync<string>(Module, FormMode)).ShouldBe("compact");
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_the_server_module_values_live_in_memory_only()
    {
        var server = new FakeServer { Missing = true };
        var (service, _) = Create(server);

        (await service.GetAsync(Module, FormMode)).ShouldBeNull();
        await service.SetAsync(Module, FormMode, "compact");
        (await service.GetAsync<string>(Module, FormMode)).ShouldBe("compact");
        server.Requests.ShouldBe(["GET api/preferences/dynamicfields"]);
    }

    [Fact]
    public async Task A_refused_write_says_why_and_stays_set_for_the_session()
    {
        var server = new FakeServer { RefuseWrites = HttpStatusCode.Forbidden };
        var (service, _) = Create(server);

        var error = await Should.ThrowAsync<UserPreferenceException>(() => service.SetAsync(Module, FormMode, "compact"));
        error.Status.ShouldBe(403);
        (await service.GetAsync<string>(Module, FormMode)).ShouldBe("compact");
    }

    [Fact]
    public async Task Bad_modules_keys_and_large_values_are_refused_before_anything_is_sent()
    {
        var server = new FakeServer();
        var (service, _) = Create(server);

        await Should.ThrowAsync<ArgumentException>(async () => await service.GetAsync("DynamicFields", "x"));
        await Should.ThrowAsync<ArgumentException>(async () => await service.GetAsync(Module, "-x"));
        await Should.ThrowAsync<ArgumentException>(() => service.SetAsync(Module, "x", new string('a', UserPreferenceLimits.MaxValueBytes)));
        server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_in_memory_preferences_keep_the_same_limits()
    {
        var preferences = new InMemoryUserPreferences();
        await preferences.SetAsync(Module, FormMode, new { mode = "compact" });
        (await preferences.GetAsync<JsonElement>(Module, FormMode)).GetProperty("mode").GetString().ShouldBe("compact");

        for (var i = 1; i < UserPreferenceLimits.MaxEntries; i++) await preferences.SetAsync("m", $"k{i}", i);
        (await Should.ThrowAsync<UserPreferenceException>(() => preferences.SetAsync("m", "one-more", 1))).Status.ShouldBe(409);
        await preferences.SetAsync(Module, FormMode, "replacing is fine");
    }

    private static (UserPreferenceService Service, FakeAuth Auth) Create(FakeServer server, Func<DateTimeOffset>? now = null)
    {
        var auth = new FakeAuth();
        auth.SignIn("user-1", "acme");
        var service = new UserPreferenceService(new Factory(server), auth) { Now = now ?? (() => DateTimeOffset.UtcNow) };
        return (service, auth);
    }

    private sealed class FakeAuth : AuthenticationStateProvider
    {
        private ClaimsPrincipal _user = new(new ClaimsIdentity());

        public void SignIn(string user, string tenant) =>
            _user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user), new Claim("tenant", tenant)], "test"));

        public void SignOut() => _user = new ClaimsPrincipal(new ClaimsIdentity());

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(_user));
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.test/") };
    }

    /// <summary>The preferences core module's routes, in memory.</summary>
    private sealed class FakeServer : HttpMessageHandler
    {
        public Dictionary<string, Dictionary<string, string>> Values { get; } = new();
        public List<string> Requests { get; } = [];
        public bool Missing { get; init; }
        public HttpStatusCode? RefuseWrites { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath.TrimStart('/');
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add($"{request.Method} {request.RequestUri.GetComponents(UriComponents.Path, UriFormat.UriEscaped)}{(body is null ? "" : " " + body)}");
            if (Missing) return new HttpResponseMessage(HttpStatusCode.NotFound);

            var parts = path.Split('/', 4); // api, preferences, module, key
            var module = Uri.UnescapeDataString(parts[2]);
            if (request.Method == HttpMethod.Get && parts.Length == 3)
            {
                var values = Values.GetValueOrDefault(module) ?? [];
                var json = $"{{\"module\":\"{module}\",\"values\":{{{string.Join(',', values.Select(v => $"\"{v.Key}\":{v.Value}"))}}}}}";
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            if (RefuseWrites is { } status)
                return new HttpResponseMessage(status) { Content = new StringContent("{}", Encoding.UTF8, "application/problem+json") };

            var key = string.Join('/', parts[3].Split('/').Select(Uri.UnescapeDataString));
            if (request.Method == HttpMethod.Put) (Values.TryGetValue(module, out var m) ? m : Values[module] = [])[key] = body!;
            else Values.GetValueOrDefault(module)?.Remove(key);
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
