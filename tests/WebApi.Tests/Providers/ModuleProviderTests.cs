using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Keywords;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Contracts.Publishing;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Trends;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Providers;
using soft.square.net.WebApi.Tenancy;

namespace soft.square.net.WebApi.Tests.Providers;

/// <summary>
/// The host side of provider contracts: every declared provider is asked, in process when its module is served here and
/// over HTTP otherwise, and every failure is an answer with a problem.
/// </summary>
public sealed class ModuleProviderTests
{
    private static readonly TenantInfo Acme = new("acme", "Acme", TenantStatus.Active, [], "", "");
    private static readonly PublishCheckRequest Post = new("post-1", 3, ["ar"]);

    private readonly FakeDirectory _directory = new();
    private readonly ProviderRegistry _registry = new();
    private readonly ModuleEndpointDataSource _endpoints = new();
    private readonly ProviderOptions _options = new();
    private readonly FakeHttp _http = new();
    private string? _authorization = "Bearer caller-token";

    private ModuleProviders Providers(TenantInfo? tenant = null)
    {
        var context = new TenantContext();
        if (tenant is not null) context.Use(tenant, "test");
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        if (_authorization is not null) accessor.HttpContext.Request.Headers.Authorization = _authorization;
        return new ModuleProviders(_directory, _registry, _endpoints, Options.Create(new ModuleRuntimeOptions()), Options.Create(_options),
            context, new ServiceCollection().BuildServiceProvider(), accessor, _http, new ConfigurationBuilder().Build(),
            NullLogger<ModuleProviders>.Instance);
    }

    private IPublishChecks Checks(TenantInfo? tenant = null) => new PublishChecks(Providers(tenant ?? Acme));

    /// <summary>A loaded, routed module whose container registers <paramref name="register"/>.</summary>
    private IServiceProvider Load(string moduleId, Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        services.AddScoped<TenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddScoped<ITenantScopeInitializer>(sp => sp.GetRequiredService<TenantContext>());
        services.AddLogging();
        register(services);
        var provider = services.BuildServiceProvider();
        _registry.Loaded(moduleId, provider);
        _endpoints.Set(moduleId, []);
        return provider;
    }

    [Fact]
    public async Task No_provider_means_nothing_to_wait_for()
    {
        var outcome = await Checks().CheckAsync(Post);

        outcome.Answers.ShouldBeEmpty();
        outcome.CanPublish.ShouldBeTrue();
    }

    [Fact]
    public async Task A_loaded_provider_answers_in_process_in_the_callers_tenant()
    {
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        Load("seo", s => s.AddScoped<IPublishCheck>(sp => new FakeCheck("seo", sp.GetRequiredService<ITenantContext>().Required.Id)));

        var outcome = await Checks().CheckAsync(Post);

        var answer = outcome.Answers.ShouldHaveSingleItem();
        (answer.Module, answer.Key, answer.Answered).ShouldBe(("seo", "seo", true));
        answer.Result!.Findings.Select(f => f.Message).ShouldBe(["acme:post-1:3"]);
        outcome.CanPublish.ShouldBeFalse(); // the fake's finding blocks
        outcome.Blocking.ShouldHaveSingleItem().Rule.ShouldBe("image-alt");
        outcome.Missing.ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_provider_is_asked_and_the_one_that_fails_is_missing()
    {
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        _directory.Add(ProviderContracts.PublishCheck, "ai", "ai.readability");
        _directory.Add(ProviderContracts.PublishCheck, "legal", "legal");
        Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo") { Pass = true }));
        Load("ai", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("ai.readability") { Throw = new InvalidOperationException("boom") }));
        Load("legal", _ => { }); // declared, not registered

        var outcome = await Checks().CheckAsync(Post);

        outcome.Answers.Select(a => a.Module).ShouldBe(["ai", "legal", "seo"]);
        outcome.Missing.Select(a => (a.Key, a.Problem)).ShouldBe([
            ("ai.readability", "It failed."),
            ("legal", "Module 'legal' declares it but does not register it.")]);
        outcome.CanPublish.ShouldBeFalse();
        outcome.Blocking.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_provider_that_refuses_or_hangs_does_not_answer()
    {
        _options.Timeout = TimeSpan.FromMilliseconds(150);
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        _directory.Add(ProviderContracts.PublishCheck, "slow", "slow");
        Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo") { Throw = new UnauthorizedAccessException() }));
        Load("slow", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("slow") { Hang = true }));

        var outcome = await Checks().CheckAsync(Post);

        outcome.Missing.Select(a => a.Key).ShouldBe(["seo", "slow"]);
        outcome.Missing[0].Problem.ShouldBe("It refused the caller.");
        outcome.Missing[1].Problem!.ShouldStartWith("It did not answer within");
    }

    [Fact]
    public async Task A_caller_that_gives_up_is_not_told_that_checks_are_missing()
    {
        _directory.Add(ProviderContracts.PublishCheck, "slow", "slow");
        Load("slow", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("slow") { Hang = true }));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Should.ThrowAsync<OperationCanceledException>(() => Checks().CheckAsync(Post, cancel.Token));
    }

    [Fact]
    public async Task Without_a_tenant_nobody_is_asked_and_a_bad_request_is_refused()
    {
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo")));

        var outcome = await new PublishChecks(Providers(tenant: null)).CheckAsync(Post);
        outcome.Missing.ShouldHaveSingleItem().Problem.ShouldBe("There is no tenant to ask for.");

        await Should.ThrowAsync<ArgumentException>(() => Checks().CheckAsync(Post with { Version = 0 }));
        await Should.ThrowAsync<ArgumentException>(() => Checks().CheckAsync(Post with { PostId = "" }));
    }

    [Fact]
    public async Task A_released_module_is_asked_over_http_and_without_an_address_it_is_missing()
    {
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        var module = Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo")));
        await _registry.ReleasingAsync("seo", module);

        (await Checks().CheckAsync(Post)).Missing.ShouldHaveSingleItem().Problem
            .ShouldBe("Its module is not active on this replica, and Providers:RemoteBaseUrl is not set.");
    }

    [Fact]
    public async Task A_module_loaded_but_not_routed_here_is_asked_over_http_as_the_caller()
    {
        _options.RemoteBaseUrl = "http://pools.internal/";
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        // The module in the other pool: the host endpoint over its own container.
        var remote = Load("seo", s => s.AddScoped<IPublishCheck>(sp => new FakeCheck("seo", sp.GetRequiredService<ITenantContext>().Tenant?.Id ?? "none")));
        _endpoints.Remove("seo");
        _http.Serve = request => ServeAsync(remote, ProviderContract.PublishCheck, "seo", request);

        var outcome = await Checks().CheckAsync(Post);

        var sent = _http.Sent.ShouldHaveSingleItem();
        sent.RequestUri!.ToString().ShouldBe("http://pools.internal/api/seo/providers/publish-check/seo");
        sent.Headers.Authorization!.ToString().ShouldBe("Bearer caller-token");
        sent.Headers.GetValues(TenancyNames.Header).ShouldBe(["acme"]);
        var answer = outcome.Answers.ShouldHaveSingleItem();
        answer.Answered.ShouldBeTrue();
        answer.Result!.Findings.ShouldHaveSingleItem().Level.ShouldBe(PublishCheckLevel.Blocks);
        answer.Result.Findings[0].Where.ShouldBe(new PublishFindingWhere("block-7", "image", "ar"));
    }

    [Fact]
    public async Task Over_http_a_refusal_an_unknown_route_and_no_caller_are_problems()
    {
        _options.RemoteBaseUrl = "http://pools.internal/";
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");

        _http.Serve = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("It refused the caller.");

        _http.Serve = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("No pool serves it.");

        _http.Serve = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("not json") });
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("It gave an answer that cannot be read.");

        _authorization = null;
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("Its module runs in another pool, and there is no caller to ask as.");
    }

    [Fact]
    public async Task A_provider_that_says_why_it_cannot_answer_is_shown_and_other_exceptions_are_not()
    {
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        _directory.Add(ProviderContracts.PublishCheck, "ai", "ai.readability");
        Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo")
        {
            Throw = new ProviderProblemException("DynamicFields could not be reached to render the post.", new HttpRequestException("10.0.0.7:5001"))
        }));
        Load("ai", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("ai.readability")
        {
            Throw = new InvalidOperationException("Server=db;Password=secret")
        }));

        var outcome = await Checks().CheckAsync(Post);

        outcome.Missing.Select(a => (a.Key, a.Problem)).ShouldBe([
            ("ai.readability", "It failed."),
            ("seo", "DynamicFields could not be reached to render the post.")]);
    }

    [Fact]
    public async Task A_problem_message_is_required_trimmed_and_cut()
    {
        Should.Throw<ArgumentException>(() => new ProviderProblemException(" "));
        Should.Throw<ArgumentNullException>(() => new ProviderProblemException(null!));
        new ProviderProblemException("  Why.  ").Message.ShouldBe("Why.");
        var cut = new ProviderProblemException(new string('x', 2000)).Message;
        cut.Length.ShouldBe(ProviderProblemException.MaxMessageLength);
        cut.ShouldEndWith("…");
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Over_http_the_other_pools_problem_is_shown_in_the_callers_language()
    {
        _options.RemoteBaseUrl = "http://pools.internal/";
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");
        // The module in the other pool, behind the host endpoint: its ProviderProblemException becomes a 503 ProblemDetails.
        var remote = Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo")
        {
            Throw = new ProviderProblemException("DynamicFields could not be reached to render the post.")
        }));
        _endpoints.Remove("seo");
        _http.Serve = request => ServeAsync(remote, ProviderContract.PublishCheck, "seo", request);

        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("ar");
        try
        {
            var outcome = await Checks().CheckAsync(Post);

            outcome.Missing.ShouldHaveSingleItem().Problem.ShouldBe("DynamicFields could not be reached to render the post.");
            _http.Sent.ShouldHaveSingleItem().Headers.AcceptLanguage.Select(l => l.Value).ShouldBe(["ar"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public async Task Over_http_a_failure_says_the_problem_details_detail_else_its_title_else_the_status()
    {
        _options.RemoteBaseUrl = "http://pools.internal/";
        _directory.Add(ProviderContracts.PublishCheck, "seo", "seo");

        _http.Serve = _ => Problem(HttpStatusCode.ServiceUnavailable, """{"title":"Service Unavailable","status":503,"detail":"The index is rebuilding."}""");
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("The index is rebuilding.");

        _http.Serve = _ => Problem(HttpStatusCode.BadGateway, """{"title":"Seo is starting.","status":502}""");
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("Seo is starting.");

        _http.Serve = _ => Problem(HttpStatusCode.InternalServerError, """{"status":500,"detail":"  "}""");
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("It answered HTTP 500.");

        // Not a ProblemDetails (an empty 500, a developer page, a proxy's HTML): only the status.
        _http.Serve = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("It answered HTTP 500.");
        _http.Serve = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent("<html>System.Exception: boom</html>", System.Text.Encoding.UTF8, "text/html")
        });
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("It answered HTTP 502.");
        _http.Serve = _ => Problem(HttpStatusCode.ServiceUnavailable, "{ not json");
        (await Checks().CheckAsync(Post)).Missing.Single().Problem.ShouldBe("It answered HTTP 503.");

        // A long detail is cut.
        _http.Serve = _ => Problem(HttpStatusCode.ServiceUnavailable, JsonSerializer.Serialize(new { detail = new string('x', 2000) }));
        (await Checks().CheckAsync(Post)).Missing.Single().Problem!.Length.ShouldBe(ProviderProblemException.MaxMessageLength);
    }

    [Fact]
    public async Task The_endpoint_answers_a_providers_problem_as_a_503_with_its_message_and_hides_other_exceptions()
    {
        var module = Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo")
        {
            Throw = new ProviderProblemException("DynamicFields could not be reached to render the post.")
        }));

        var response = await ServeAsync(module, ProviderContract.PublishCheck, "seo", Body(Post));

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("detail").GetString().ShouldBe("DynamicFields could not be reached to render the post.");

        var failing = Load("ai", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("ai") { Throw = new InvalidOperationException("secret") }));
        await Should.ThrowAsync<InvalidOperationException>(() => ServeAsync(failing, ProviderContract.PublishCheck, "ai", Body(Post)));
    }

    [Fact]
    public async Task The_endpoint_refuses_bad_bodies_and_undeclared_keys()
    {
        var module = Load("seo", s => s.AddScoped<IPublishCheck>(_ => new FakeCheck("seo")));

        var bad = await ServeAsync(module, ProviderContract.PublishCheck, "seo", Body(new { postId = "", version = 1, cultures = Array.Empty<string>() }));
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var missing = await ServeAsync(module, ProviderContract.PublishCheck, "legal", Body(Post));
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Keyword_sources_that_run_on_request_only_answer_nothing_on_save_and_answers_are_cleaned()
    {
        _directory.Add(ProviderContracts.KeywordSuggester, "seo", "seo.text");
        _directory.Add(ProviderContracts.KeywordSuggester, "ai", "ai");
        var ai = new FakeSuggester("ai", onRequestOnly: true);
        Load("seo", s => s.AddScoped<IKeywordSuggester>(_ => new FakeSuggester("seo.text", onRequestOnly: false)));
        Load("ai", s => s.AddScoped<IKeywordSuggester>(_ => ai));
        var suggesters = new KeywordSuggesters(Providers(Acme));
        var request = new KeywordSuggestionRequest("post-1", 3, "ar") { Take = 2 };

        var onSave = await suggesters.SuggestAsync(request);
        onSave.Single(a => a.Key == "ai").Result.ShouldBeEmpty();
        ai.Asked.ShouldBe(0);
        // Three suggestions, one invalid: the invalid one is dropped, then at most Take are kept.
        onSave.Single(a => a.Key == "seo.text").Result!.Select(s => s.ConceptId ?? s.Name).ShouldBe(["cairo", "nile"]);

        var asked = await suggesters.SuggestAsync(request with { OnRequest = true });
        asked.Single(a => a.Key == "ai").Result!.Count.ShouldBe(2);
        ai.Asked.ShouldBe(1);
    }

    [Fact]
    public async Task A_new_draft_at_version_0_is_asked_for_and_a_negative_version_is_refused()
    {
        _directory.Add(ProviderContracts.KeywordSuggester, "seo", "seo.text");
        Load("seo", s => s.AddScoped<IKeywordSuggester>(_ => new FakeSuggester("seo.text", onRequestOnly: false)));
        var suggesters = new KeywordSuggesters(Providers(Acme));

        var answers = await suggesters.SuggestAsync(new KeywordSuggestionRequest("38", 0, "en"));
        answers.Single(a => a.Key == "seo.text").Result.ShouldNotBeNull().ShouldNotBeEmpty();

        await Should.ThrowAsync<ArgumentException>(() => suggesters.SuggestAsync(new KeywordSuggestionRequest("38", -1, "en")));
    }

    [Fact]
    public async Task Trend_sources_answer_on_their_own_and_invalid_topics_are_dropped()
    {
        _directory.Add(ProviderContracts.TrendSource, "seo", "seo.wikipedia");
        Load("seo", s => s.AddScoped<ITrendSource>(_ => new FakeTrends()));

        var answers = await new TrendSources(Providers(Acme)).TrendsAsync(new TrendRequest(["ar"]));

        answers.ShouldHaveSingleItem().Result!.Select(t => t.Topic).ShouldBe(["Cairo"]);
        await Should.ThrowAsync<ArgumentException>(() => new TrendSources(Providers(Acme)).TrendsAsync(new TrendRequest(["ar"]) { Take = 0 }));
    }

    // --- helpers ---

    private static Task<HttpResponseMessage> Problem(HttpStatusCode status, string json) =>
        Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/problem+json")
        });

    private static Stream Body(object body) => new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(body, ProviderContract.Json));

    private static async Task<HttpResponseMessage> ServeAsync(IServiceProvider module, ProviderContract contract, string key, HttpRequestMessage request)
    {
        await using var scope = module.CreateTenantScope(request.Headers.GetValues(TenancyNames.Header).Single() is "acme" ? Acme : throw new InvalidOperationException());
        return await ServeInAsync(scope.ServiceProvider, contract, key, await request.Content!.ReadAsStreamAsync());
    }

    private static async Task<HttpResponseMessage> ServeAsync(IServiceProvider module, ProviderContract contract, string key, Stream body)
    {
        await using var scope = module.CreateTenantScope(Acme);
        return await ServeInAsync(scope.ServiceProvider, contract, key, body);
    }

    /// <summary>Runs the host endpoint's handler in a module scope, as the route would, and returns its response.</summary>
    private static async Task<HttpResponseMessage> ServeInAsync(IServiceProvider services, ProviderContract contract, string key, Stream body)
    {
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = "POST";
        http.Request.ContentType = "application/json";
        http.Request.Body = body;
        var output = new MemoryStream();
        http.Response.Body = output;
        var result = await contract.ServeAsync(http, key, CancellationToken.None);
        await result.ExecuteAsync(http);
        var content = new ByteArrayContent(output.ToArray());
        if (http.Response.ContentType is { } type) content.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse(type);
        return new HttpResponseMessage((HttpStatusCode)http.Response.StatusCode) { Content = content };
    }

    private IModuleAccessChecks Access(TenantInfo? tenant = null) => new ModuleAccessChecks(Providers(tenant),
        new ModuleAccessDirectory(_directory, TimeProvider.System, NullLogger<ModuleAccessDirectory>.Instance), Options.Create(_options));

    [Fact]
    public async Task An_access_check_is_asked_of_the_named_modules_that_declare_one_with_or_without_a_tenant()
    {
        _directory.Add(ProviderContracts.ModuleAccess, "organization", "organization");
        _directory.Add(ProviderContracts.ModuleAccess, "other", "other");
        var tenants = new List<string?>();
        Load("organization", s => s.AddScoped<IModuleAccessCheck>(sp =>
            new FakeAccess("organization", () => tenants.Add(sp.GetRequiredService<ITenantContext>().Tenant?.Id))));

        var none = await Access().AskAsync(["organization", "files"]);
        var acme = await Access(Acme).AskAsync(["organization"]);

        none.ShouldHaveSingleItem().Result.ShouldBe(new ModuleAccessResult(true));
        acme.ShouldHaveSingleItem().Answered.ShouldBeTrue();
        tenants.ShouldBe([null, "acme"]);
    }

    [Fact]
    public async Task An_access_check_that_fails_has_no_answer()
    {
        _directory.Add(ProviderContracts.ModuleAccess, "organization", "organization");
        Load("organization", s => s.AddScoped<IModuleAccessCheck>(_ => new FakeAccess("organization", () => throw new IOException("down"))));

        (await Access(Acme).AskAsync(["organization"])).ShouldHaveSingleItem().Answered.ShouldBeFalse();
    }

    [Fact]
    public async Task Over_http_an_access_check_carries_the_callers_token_and_no_tenant_the_request_has_not()
    {
        _options.RemoteBaseUrl = "http://pools.internal/";
        _directory.Add(ProviderContracts.ModuleAccess, "organization", "organization");
        _http.Serve = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"hasAccess\":false}", System.Text.Encoding.UTF8, "application/json")
        });

        var answers = await Access().AskAsync(["organization"]);

        answers.ShouldHaveSingleItem().Result.ShouldBe(new ModuleAccessResult(false));
        var sent = _http.Sent.ShouldHaveSingleItem();
        sent.RequestUri!.ToString().ShouldBe("http://pools.internal/api/organization/providers/module-access/organization");
        sent.Headers.Authorization!.ToString().ShouldBe("Bearer caller-token");
        sent.Headers.Contains(TenancyNames.Header).ShouldBeFalse();
    }

    [Fact]
    public void Only_the_access_check_route_of_a_module_runs_without_a_tenant()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        var app = builder.Build();

        ProviderEndpoints.Map(app.MapGroup("/api/organization"),
            [new ModuleProvider(ProviderContracts.ModuleAccess, "organization"), new ModuleProvider(ProviderContracts.PublishCheck, "org")]);

        var routes = ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .ToDictionary(e => e.RoutePattern.RawText!, e => e.Metadata.GetMetadata<TenantOptionalMetadata>() is not null);
        routes.ShouldBe(new Dictionary<string, bool>
        {
            ["/api/organization/providers/{contract}/{key}"] = false,
            ["/api/organization/providers/module-access/{key}"] = true
        }, ignoreOrder: true);
    }

    private sealed class FakeAccess(string key, Action asked) : IModuleAccessCheck
    {
        public string Key => key;

        public Task<ModuleAccessResult> CheckAsync(ModuleAccessRequest request, CancellationToken ct = default)
        {
            asked();
            return Task.FromResult(new ModuleAccessResult(true));
        }
    }

    private sealed class FakeDirectory : IProviderDirectory
    {
        private readonly List<(string Contract, DeclaredProvider Provider)> _all = [];

        public void Add(string contract, string moduleId, string key) => _all.Add((contract, new DeclaredProvider(moduleId, moduleId, key)));

        public Task<IReadOnlyList<DeclaredProvider>> ListAsync(string contract, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<DeclaredProvider>>([.. _all.Where(p => p.Contract == contract).Select(p => p.Provider)]);
    }

    private sealed class FakeHttp : IHttpClientFactory
    {
        public List<HttpRequestMessage> Sent { get; } = [];
        public Func<HttpRequestMessage, Task<HttpResponseMessage>> Serve { get; set; } = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

        public HttpClient CreateClient(string name) => new(new Handler(this));

        private sealed class Handler(FakeHttp owner) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                owner.Sent.Add(request);
                return owner.Serve(request);
            }
        }
    }

    private sealed class FakeCheck(string key, string tenant = "acme") : IPublishCheck
    {
        public string Key => key;
        public bool Pass { get; init; }
        public bool Hang { get; init; }
        public Exception? Throw { get; init; }

        public async Task<PublishCheckResult> CheckAsync(PublishCheckRequest request, CancellationToken ct)
        {
            if (Hang) await Task.Delay(TimeSpan.FromMinutes(1), CancellationToken.None); // ignores the token on purpose
            if (Throw is not null) throw Throw;
            return Pass
                ? PublishCheckResult.Pass
                : new([new PublishFinding("image-alt", PublishCheckLevel.Blocks, $"{tenant}:{request.PostId}:{request.Version}")
                {
                    Fix = "Add alternative text.",
                    Where = new("block-7", "image", "ar")
                }]);
        }
    }

    private sealed class FakeSuggester(string key, bool onRequestOnly) : IKeywordSuggester
    {
        public int Asked { get; private set; }
        public string Key => key;
        public bool OnRequestOnly => onRequestOnly;

        public Task<IReadOnlyList<KeywordSuggestion>> SuggestAsync(KeywordSuggestionRequest request, CancellationToken ct)
        {
            Asked++;
            return Task.FromResult<IReadOnlyList<KeywordSuggestion>>([
                new KeywordSuggestion(0.9) { ConceptId = "cairo", Reasons = ["In the headline"], Fits = [KeywordFits.About] },
                new KeywordSuggestion(1.5) { ConceptId = "too-strong" },
                new KeywordSuggestion(0.4) { Name = "nile", Type = "Place" },
                new KeywordSuggestion(0.2) { ConceptId = "delta" }]);
        }
    }

    private sealed class FakeTrends : ITrendSource
    {
        public string Key => "seo.wikipedia";

        public Task<IReadOnlyList<Trend>> TrendsAsync(TrendRequest request, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<Trend>>([
                new Trend("Cairo", 0.8) { Signal = TrendSignals.Spike, ConceptId = "cairo" },
                new Trend(" ", 0.5)]);
    }
}
