using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Security;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>The host's side of the user-name lookup, against a fake identity service.</summary>
public sealed class IdentityServiceUserNamesTests
{
    private readonly FakeIdentity _identity = new();

    private IdentityServiceUserNames Names(string? tenant = "acme", bool signedIn = true, string? internalUrl = null)
    {
        var http = new DefaultHttpContext();
        if (signedIn) http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "me")], "test"));
        http.Request.Headers.Authorization = "Bearer the-callers-token";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Authority"] = "https://login.example/id",
            ["Auth:UserNames:BaseUrl"] = internalUrl,
        }).Build();
        return new IdentityServiceUserNames(_identity, new HttpContextAccessor { HttpContext = http }, new FakeTenant(tenant),
            configuration, NullLogger<IdentityServiceUserNames>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task It_asks_the_callers_tenant_with_the_callers_own_token()
    {
        _identity.Body = """[{"userId":"u1","displayName":"Mona"}]""";

        var names = await Names().ResolveAsync(["u1", "u1", "", "u2"], Ct);

        names.ShouldBe([new UserDisplayName("u1", "Mona")]);
        _identity.Url.ShouldBe("https://login.example/id/api/tenants/acme/user-names");
        _identity.Authorization.ShouldBe("Bearer the-callers-token");
        _identity.Sent.ShouldBe("""{"ids":["u1","u2"]}""");
    }

    [Fact]
    public async Task The_internal_address_wins_over_the_authority()
    {
        await Names(internalUrl: "http://identity:8080/").ResolveAsync(["u1"], Ct);

        _identity.Url.ShouldBe("http://identity:8080/api/tenants/acme/user-names");
    }

    [Fact]
    public async Task Only_the_ids_asked_for_come_back_and_nothing_but_the_name()
    {
        _identity.Body = """[{"userId":"u1","displayName":"Mona","email":"m@x.test"},{"userId":"other","displayName":"X"},{"userId":"u2","displayName":" "}]""";

        (await Names().ResolveAsync(["u1", "u2"], Ct)).ShouldBe([new UserDisplayName("u1", "Mona")]);
    }

    [Fact]
    public async Task No_ids_means_no_call()
    {
        (await Names().ResolveAsync([], Ct)).ShouldBeEmpty();
        _identity.Url.ShouldBeNull();
    }

    [Fact]
    public async Task More_ids_than_the_limit_are_refused() =>
        await Should.ThrowAsync<ArgumentException>(() => Names().ResolveAsync(
            Enumerable.Range(0, IUserNames.MaxIds + 1).Select(i => $"u{i}").ToArray(), Ct));

    [Fact]
    public async Task Without_a_tenant_or_a_signed_in_caller_nothing_is_sent()
    {
        await Should.ThrowAsync<UserNamesUnavailableException>(() => Names(tenant: null).ResolveAsync(["u1"], Ct));
        await Should.ThrowAsync<UserNamesUnavailableException>(() => Names(signedIn: false).ResolveAsync(["u1"], Ct));
        _identity.Url.ShouldBeNull();
    }

    [Fact]
    public async Task A_refusal_stays_a_refusal_and_other_failures_are_unavailable()
    {
        _identity.Status = HttpStatusCode.Forbidden;
        await Should.ThrowAsync<UnauthorizedAccessException>(() => Names().ResolveAsync(["u1"], Ct));

        foreach (var status in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.NotFound, HttpStatusCode.InternalServerError })
        {
            _identity.Status = status;
            await Should.ThrowAsync<UserNamesUnavailableException>(() => Names().ResolveAsync(["u1"], Ct));
        }

        _identity.Status = HttpStatusCode.OK;
        _identity.Body = "<html>not the service</html>";
        await Should.ThrowAsync<UserNamesUnavailableException>(() => Names().ResolveAsync(["u1"], Ct));

        _identity.Failure = new HttpRequestException("no route");
        await Should.ThrowAsync<UserNamesUnavailableException>(() => Names().ResolveAsync(["u1"], Ct));
    }

    private sealed class FakeIdentity : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Body { get; set; } = "[]";
        public Exception? Failure { get; set; }
        public string? Url { get; private set; }
        public string? Authorization { get; private set; }
        public string? Sent { get; private set; }

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.ToString();
            Authorization = request.Headers.Authorization?.ToString();
            Sent = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (Failure is not null) throw Failure;
            return new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeTenant(string? id) : ITenantContext
    {
        public TenantInfo? Tenant => null;
        public string? ResolvedBy => id is null ? null : "claim";
        public string? TenantId => id;
    }
}
