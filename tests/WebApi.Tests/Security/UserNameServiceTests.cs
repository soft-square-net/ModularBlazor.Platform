using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using soft.square.net.ModularBlazor.BlzWebClient.Services;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>The Blazor client's <c>IUserNameService</c>: batches, its short cache, and whose names it may reuse.</summary>
public sealed class UserNameServiceTests
{
    private readonly FakeApi _api = new();
    private readonly Authentication _authentication = new();
    private readonly UserNameService _names;

    public UserNameServiceTests() => _names = new UserNameService(_api, _authentication);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ids_are_asked_once_in_batches_and_those_without_a_name_are_absent()
    {
        var ids = Enumerable.Range(0, 250).Select(i => (string?)$"u{i}").Append("u0").Append(null).Append("").Append("hidden").ToArray();

        var first = await _names.ResolveAsync(ids, Ct);
        var second = await _names.ResolveAsync(ids, Ct);

        _api.Batches.Select(b => b.Length).ShouldBe([200, 51]);
        first.Count.ShouldBe(250);
        first.ContainsKey("hidden").ShouldBeFalse();
        second.Count.ShouldBe(250);
    }

    [Fact]
    public async Task Another_tenant_or_user_never_gets_the_cached_names()
    {
        await _names.ResolveAsync(["u1"], Ct);

        _authentication.SignIn("me", "globex");
        await _names.ResolveAsync(["u1"], Ct);
        _authentication.SignIn("someone-else", "globex");
        await _names.ResolveAsync(["u1"], Ct);

        _api.Batches.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Signed_out_nothing_is_asked_or_answered()
    {
        await _names.ResolveAsync(["u1"], Ct);

        _authentication.SignOut();

        (await _names.ResolveAsync(["u1"], Ct)).ShouldBeEmpty();
        _api.Batches.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_failed_call_does_not_throw_and_is_tried_again()
    {
        _api.Status = HttpStatusCode.ServiceUnavailable;
        (await _names.ResolveAsync(["u1"], Ct)).ShouldBeEmpty();

        _api.Status = HttpStatusCode.OK;
        (await _names.ResolveAsync(["u1"], Ct))["u1"].ShouldBe("Name of u1");
    }

    private sealed class Authentication : AuthenticationStateProvider
    {
        private AuthenticationState _state = State("me", "acme");

        private static AuthenticationState State(string sub, string tenant) =>
            new(new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", sub), new Claim("tenant", tenant)], "test")));

        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(_state);

        public void SignIn(string sub, string tenant) => Change(State(sub, tenant));

        public void SignOut() => Change(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

        private void Change(AuthenticationState state)
        {
            _state = state;
            NotifyAuthenticationStateChanged(Task.FromResult(state));
        }
    }

    /// <summary>Names every id except "hidden".</summary>
    private sealed class FakeApi : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public List<string[]> Batches { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("http://gateway/") };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var ids = body.RootElement.GetProperty("ids").EnumerateArray().Select(e => e.GetString()!).ToArray();
            if (Status != HttpStatusCode.OK) return new HttpResponseMessage(Status);
            Batches.Add(ids);
            var names = ids.Where(id => id != "hidden").Select(id => new { userId = id, displayName = $"Name of {id}" });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(names), Encoding.UTF8, "application/json"),
            };
        }
    }
}
