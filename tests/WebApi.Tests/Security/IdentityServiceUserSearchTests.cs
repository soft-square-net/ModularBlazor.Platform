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

/// <summary>
/// The host's side of the member search: callers who hold users.email.read go through the members client (addresses
/// included); everyone else, and everyone when the client has no secret, with their own token (names only).
/// </summary>
public sealed class IdentityServiceUserSearchTests
{
    private const string SearchBody = """
        {"items":[{"userId":"u1","displayName":" Mona ","email":"mona@acme.test","status":"Active"},
                  {"userId":"u2","displayName":"Former","email":"former@acme.test","status":"suspended"},
                  {"userId":"","displayName":"No id"},{"userId":"u3","displayName":" "}],"hasMore":true}
        """;

    private readonly FakeIdentity _identity = new();

    private IdentityServiceUserSearch Search(bool mayReadEmails, string? secret = "s3cret")
    {
        var http = new DefaultHttpContext();
        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "me")], "test"));
        http.Request.Headers.Authorization = "Bearer the-callers-token";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:Authority"] = "https://login.example/id",
            ["Auth:Members:ClientSecret"] = secret,
        }).Build();
        var tokens = new MembersClientTokens(_identity, configuration, TimeProvider.System, NullLogger<MembersClientTokens>.Instance);
        return new IdentityServiceUserSearch(_identity, new HttpContextAccessor { HttpContext = http }, new FakeTenant("acme"),
            new FakeAccess(mayReadEmails), tokens, configuration, NullLogger<IdentityServiceUserSearch>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_caller_without_the_permission_searches_with_their_own_token_and_gets_no_addresses()
    {
        _identity.SearchBody = SearchBody;

        var page = await Search(mayReadEmails: false).SearchAsync(new UserSearchRequest("mo", 0, 20), Ct);

        var call = _identity.Calls.ShouldHaveSingleItem();
        call.Url.ShouldBe("https://login.example/id/api/tenants/acme/member-search");
        call.Authorization.ShouldBe("Bearer the-callers-token");
        call.Body.ShouldContain("\"includeEmails\":false");
        page.EmailsIncluded.ShouldBeFalse();
        page.HasMore.ShouldBeTrue();
        page.Items.ShouldBe([new UserSummary("u1", "Mona", null, UserStatuses.Active), new UserSummary("u2", "Former", null, UserStatuses.Suspended)]);
    }

    [Fact]
    public async Task A_caller_with_the_permission_searches_with_the_members_client_and_gets_addresses()
    {
        _identity.SearchBody = SearchBody;

        var page = await Search(mayReadEmails: true).SearchAsync(new UserSearchRequest("mo", 0, 20), Ct);

        _identity.Calls.Select(c => c.Url).ShouldBe([
            "https://login.example/id/connect/token",
            "https://login.example/id/api/service/tenants/acme/member-search"]);
        _identity.Calls[0].Body.ShouldContain("grant_type=client_credentials");
        _identity.Calls[0].Body.ShouldContain("client_id=webapi-members");
        _identity.Calls[0].Body.ShouldContain("scope=identity.members");
        _identity.Calls[1].Authorization.ShouldBe("Bearer service-token");
        _identity.Calls[1].Body.ShouldContain("\"includeEmails\":true");
        page.EmailsIncluded.ShouldBeTrue();
        page.Items.Select(i => i.Email).ShouldBe(["mona@acme.test", "former@acme.test"]);
    }

    [Fact]
    public async Task The_members_client_token_is_kept_between_searches()
    {
        _identity.SearchBody = SearchBody;
        var search = Search(mayReadEmails: true);

        await search.SearchAsync(new UserSearchRequest("a"), Ct);
        await search.SearchAsync(new UserSearchRequest("b"), Ct);

        _identity.Calls.Count(c => c.Url.EndsWith("/connect/token")).ShouldBe(1);
    }

    [Fact]
    public async Task Without_a_secret_everyone_gets_names_only()
    {
        _identity.SearchBody = SearchBody;

        var page = await Search(mayReadEmails: true, secret: null).SearchAsync(new UserSearchRequest("mo"), Ct);

        _identity.Calls.ShouldHaveSingleItem().Url.ShouldBe("https://login.example/id/api/tenants/acme/member-search");
        page.EmailsIncluded.ShouldBeFalse();
        page.Items.ShouldAllBe(i => i.Email == null);
    }

    [Fact]
    public async Task A_refused_members_client_falls_back_to_names_only()
    {
        _identity.SearchBody = SearchBody;
        _identity.TokenStatus = HttpStatusCode.BadRequest;

        var page = await Search(mayReadEmails: true).SearchAsync(new UserSearchRequest("mo"), Ct);

        _identity.Calls.Last().Url.ShouldBe("https://login.example/id/api/tenants/acme/member-search");
        page.EmailsIncluded.ShouldBeFalse();
    }

    [Fact]
    public async Task Ids_keep_only_the_members_asked_for()
    {
        _identity.SearchBody = SearchBody;

        var page = await Search(mayReadEmails: false).SearchAsync(new UserSearchRequest(Ids: ["u2", "u2", " "]), Ct);

        _identity.Calls.ShouldHaveSingleItem().Body.ShouldContain("\"ids\":[\"u2\"]");
        page.Items.Select(i => i.UserId).ShouldBe(["u2"]);
    }

    [Fact]
    public async Task Requests_outside_the_limits_never_reach_the_identity_service()
    {
        var search = Search(mayReadEmails: false);
        await Should.ThrowAsync<ArgumentException>(() => search.SearchAsync(new UserSearchRequest(Take: 0), Ct));
        await Should.ThrowAsync<ArgumentException>(() => search.SearchAsync(new UserSearchRequest(Take: 51), Ct));
        await Should.ThrowAsync<ArgumentException>(() => search.SearchAsync(new UserSearchRequest(new string('x', 101)), Ct));
        _identity.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_non_member_is_refused_and_a_silent_service_is_unavailable()
    {
        _identity.SearchStatus = HttpStatusCode.Forbidden;
        await Should.ThrowAsync<UnauthorizedAccessException>(() => Search(false).SearchAsync(new UserSearchRequest(), Ct));

        _identity.SearchStatus = HttpStatusCode.BadGateway;
        await Should.ThrowAsync<UserNamesUnavailableException>(() => Search(false).SearchAsync(new UserSearchRequest(), Ct));
    }

    private sealed class FakeIdentity : HttpMessageHandler, IHttpClientFactory
    {
        public HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;
        public HttpStatusCode SearchStatus { get; set; } = HttpStatusCode.OK;
        public string SearchBody { get; set; } = """{"items":[],"hasMore":false}""";
        public List<(string Url, string? Authorization, string Body)> Calls { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Calls.Add((url, request.Headers.Authorization?.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
            return url.EndsWith("/connect/token")
                ? new HttpResponseMessage(TokenStatus)
                    { Content = new StringContent("""{"access_token":"service-token","expires_in":600}""", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(SearchStatus) { Content = new StringContent(SearchBody, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeTenant(string? id) : ITenantContext
    {
        public TenantInfo? Tenant => null;
        public string? ResolvedBy => id is null ? null : "claim";
        public string? TenantId => id;
    }

    private sealed class FakeAccess(bool mayReadEmails) : IAccessScopes
    {
        public string? UserId => "me";

        public Task<IReadOnlyCollection<string>> PermissionsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyCollection<string>>(mayReadEmails ? [UserPermissions.EmailRead] : []);

        public Task<bool> UserHasPermissionAsync(string userId, string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<bool> HasPermissionAsync(string permission, CancellationToken ct = default) =>
            Task.FromResult(mayReadEmails && permission == UserPermissions.EmailRead);

        public Task<bool> HasPermissionAsync(string permission, IReadOnlyCollection<string> resourceScopes, CancellationToken ct = default) =>
            HasPermissionAsync(permission, ct);

        public Task<IReadOnlyList<string>> ScopesAsync(string permission, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }
}
