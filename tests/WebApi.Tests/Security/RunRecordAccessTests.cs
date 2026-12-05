using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Security;

namespace soft.square.net.WebApi.Tests.Security;

/// <summary>
/// The per-run view check: only the record's module says yes (204), asked as the caller; everything else is a no.
/// </summary>
public sealed class RunRecordAccessTests
{
    private static readonly RunRecordRef Post = new("content", "post", "42");
    private const string Run = "run-1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly Module _module = new();

    private RunRecordAccess Access(bool signedIn = true, string? tenant = "acme", string? authorization = "Bearer caller-token",
        string? baseUrl = "http://gateway.test", string setting = RunRecordAccess.BaseUrlSetting)
    {
        var http = new DefaultHttpContext();
        if (signedIn) http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "amal")], "test"));
        if (authorization is not null) http.Request.Headers.Authorization = authorization;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [setting] = baseUrl }).Build();
        return new RunRecordAccess(new Clients(_module), new HttpContextAccessor { HttpContext = http }, new CurrentTenant(tenant),
            configuration, Options.Create(new ModuleRuntimeOptions()), NullLogger<RunRecordAccess>.Instance);
    }

    [Fact]
    public async Task The_records_module_is_asked_as_the_caller_in_the_callers_tenant()
    {
        (await Access().MayViewRunAsync(Post, Run, Ct)).ShouldBeTrue();

        var asked = _module.Requests.Single();
        asked.Method.ShouldBe(HttpMethod.Get);
        asked.RequestUri!.AbsoluteUri.ShouldBe("http://gateway.test/api/content/run-records/post/42/runs/run-1");
        asked.Headers.Authorization!.ToString().ShouldBe("Bearer caller-token");
        asked.Headers.GetValues(TenancyNames.Header).ShouldBe(["acme"]);
    }

    [Fact]
    public async Task The_lookups_address_is_used_when_there_is_no_own_one()
    {
        (await Access(setting: "Lookups:RemoteBaseUrl").MayViewRunAsync(Post, Run, Ct)).ShouldBeTrue();
        (await Access(baseUrl: "").MayViewRunAsync(Post, Run, Ct)).ShouldBeFalse();
    }

    [Theory]
    // A run that is not the record's, and a record the caller may not see, are the same 404 from the module.
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    // Anything that is not exactly 204 is no: an app's fallback page answers 200 for a route nobody maps.
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Redirect)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Only_204_is_yes(HttpStatusCode status)
    {
        _module.Status = status;
        (await Access().MayViewRunAsync(Post, Run, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_module_that_cannot_be_reached_shows_nothing()
    {
        _module.Fails = true;
        (await Access().MayViewRunAsync(Post, Run, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Without_a_caller_a_tenant_or_a_token_nobody_is_asked()
    {
        (await Access(signedIn: false).MayViewRunAsync(Post, Run, Ct)).ShouldBeFalse();
        (await Access(tenant: null).MayViewRunAsync(Post, Run, Ct)).ShouldBeFalse();
        (await Access(authorization: null).MayViewRunAsync(Post, Run, Ct)).ShouldBeFalse();
        _module.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("content", "post", "..", "run-1")]
    [InlineData("content", "post", "42/../1", "run-1")]
    [InlineData("content", "post", "42%2F1", "run-1")]
    [InlineData("content", "post", "42?x=1", "run-1")]
    [InlineData("content/../x", "post", "42", "run-1")]
    [InlineData("content", "po st", "42", "run-1")]
    [InlineData("content", "post", "42", "..")]
    [InlineData("content", "post", "42", "run/1")]
    [InlineData("content", "post", "42", "")]
    public async Task A_part_that_could_change_the_address_is_never_sent(string module, string type, string id, string run)
    {
        (await Access().MayViewRunAsync(new RunRecordRef(module, type, id), run, Ct)).ShouldBeFalse();
        _module.Requests.ShouldBeEmpty();
    }

    [Fact]
    public void A_record_is_read_from_module_type_and_id()
    {
        RunRecordRef.TryParse("content:post:42", out var record).ShouldBeTrue();
        record.ShouldBe(Post);
        RunRecordRef.TryParse("content:post:..", out _).ShouldBeFalse();
        RunRecordRef.TryParse("content:post", out _).ShouldBeFalse();
        RunRecordRef.TryParse(null, out _).ShouldBeFalse();
    }

    private sealed class Module : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.NoContent;
        public bool Fails { get; set; }
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Fails ? throw new HttpRequestException("no route to the module") : Task.FromResult(new HttpResponseMessage(Status));
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class CurrentTenant(string? id) : ITenantContext
    {
        public TenantInfo? Tenant => null;
        public string? ResolvedBy => id is null ? null : "claim";
        public string? TenantId => id;
    }
}
