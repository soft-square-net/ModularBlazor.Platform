using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Security;
using soft.square.net.WebApi.Tenancy;
using soft.square.net.WebApi.Workflows;
using soft.square.net.WebApi.Workflows.Testing;

namespace soft.square.net.WebApi.Tests.Workflows;

/// <summary>
/// A workflow provider loaded at runtime on a real host (WorkflowsFixture.Provider): installed like an upload, listed in
/// the provider catalog while active, and its action held to the command contract through its real route.
/// </summary>
public sealed class ProviderModuleTests : IAsyncLifetime
{
    private const string Issuer = "workflow-tests";
    private const string Engine = "workflow-hr";
    private const string Decider = "mona";
    private const string Tenant = "acme";
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("workflow-tests-signing-key-0123456789-abcdef");

    private readonly string _catalog = Directory.CreateTempSubdirectory("workflow-catalog-").FullName;
    private WebApplication _app = null!;
    private HttpClient _http = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tenancy:Tenants:0:Id"] = Tenant,
            ["Authentication:Schemes:Bearer:ValidIssuer"] = Issuer,
            ["Authentication:Schemes:Bearer:ValidAudiences:0"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Issuer"] = Issuer,
            ["Authentication:Schemes:Bearer:SigningKeys:0:Value"] = Convert.ToBase64String(Key),
            ["Modules:Path"] = _catalog,
            ["Workflows:Domains:hr:ClientId"] = Engine,
            ["Workflows:CatalogClients:0"] = Engine,
        });
        builder.AddPlatformTenancy("broker");
        builder.Services.AddRuntimeModules(builder.Configuration);
        builder.Services.AddPlatformWorkflowProviders();
        builder.AddPlatformSecurity("broker");

        _app = builder.Build();
        _app.UseRouting();
        _app.UsePlatformSecurity();
        new WorkflowCatalogEndpoints().AddRoutes(_app);
        _app.MapRuntimeModules();
        await _app.StartAsync(Ct);
        await _app.Services.GetRequiredService<TenantDirectory>().Ready;

        var address = _app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First();
        _http = new HttpClient { BaseAddress = new Uri(address) };
    }

    public async ValueTask DisposeAsync()
    {
        _http?.Dispose();
        if (_app is not null) await _app.DisposeAsync();
        try { Directory.Delete(_catalog, recursive: true); }
        catch (IOException) { }
    }

    private ModuleRuntime Runtime => _app.Services.GetRequiredService<ModuleRuntime>();

    private async Task<ModuleRecord> InstallAsync()
    {
        using var zip = new MemoryStream();
        System.IO.Compression.ZipFile.CreateFromDirectory(Path.Combine(AppContext.BaseDirectory, "WorkflowModules"), zip);
        zip.Position = 0;
        return await Runtime.InstallAsync(zip, "leave.zip", Ct);
    }

    private static string Token(string subject, bool acting = false)
    {
        var claims = new List<Claim> { new(PlatformClaims.Subject, subject) };
        var handler = new JsonWebTokenHandler();
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(5),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Key), SecurityAlgorithms.HmacSha256)
        };
        if (acting)
            descriptor.Claims = new Dictionary<string, object>
            {
                [ActingClaims.Actor] = new Dictionary<string, object> { ["sub"] = "admin" },
                [ActingClaims.Session] = "s1"
            };
        return handler.CreateToken(descriptor);
    }

    private async Task<HttpResponseMessage> CatalogAsync(string? subject, string? ifNoneMatch = null, bool acting = false)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, WorkflowProviderCatalog.Route);
        if (subject is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(subject, acting));
        if (ifNoneMatch is not null) request.Headers.TryAddWithoutValidation("If-None-Match", ifNoneMatch);
        return await _http.SendAsync(request, Ct);
    }

    private async Task<WorkflowProviderCatalog> ReadCatalogAsync()
    {
        var response = await CatalogAsync(Engine);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<WorkflowProviderCatalog>(Ct))!;
    }

    [Fact]
    public async Task The_catalog_lists_a_provider_only_while_it_is_active()
    {
        var empty = await ReadCatalogAsync();
        empty.Providers.ShouldBeEmpty();

        var record = await InstallAsync();
        record.Workflows!.Domain.Key.ShouldBe("hr");
        (await ReadCatalogAsync()).Providers.ShouldBeEmpty(); // installed, not active

        await Runtime.ActivateAsync("leave", Ct);
        var catalog = await ReadCatalogAsync();
        var provider = catalog.Providers.ShouldHaveSingleItem();
        provider.Module.ShouldBe("leave");
        provider.Version.ShouldBe("1.0.0");
        provider.Workflows.CommandPermission.ShouldBe("leave.workflow.command");
        provider.Workflows.Actions.ShouldHaveSingleItem().InputSchema!.Value.GetProperty("properties").TryGetProperty("note", out _).ShouldBeTrue();
        provider.Definitions.ShouldHaveSingleItem().Definition.GetProperty("name").GetString().ShouldBe("leave-request");
        catalog.Revision.ShouldNotBe(empty.Revision);
        (await CatalogAsync(Engine, $"\"{catalog.Revision}\"")).StatusCode.ShouldBe(HttpStatusCode.NotModified);

        await Runtime.DeactivateAsync("leave", Ct);
        (await ReadCatalogAsync()).Providers.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_catalog_is_for_the_workflow_identity_only()
    {
        (await CatalogAsync(null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CatalogAsync(Decider)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CatalogAsync("elsa-workflows")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await CatalogAsync("WORKFLOW-HR")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // Someone acting as the identity is refused too (no session source is loaded, so the host refuses the token).
        (await CatalogAsync(Engine, acting: true)).StatusCode.ShouldNotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_missing_definition_file_fails_the_whole_catalog()
    {
        var record = await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);
        File.Delete(Path.Combine(_catalog, "leave", record.Version, "Workflows", "leave-request.v1.json"));

        (await CatalogAsync(Engine)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task The_providers_action_meets_the_command_contract()
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);

        await WorkflowCommandContract.VerifyAsync(new Harness(this), Ct);
    }

    /// <summary>
    /// The kit has to catch a module that leaves a check out. Each case here makes the real module behave as one: what it
    /// would not check is put right before it sees the call.
    /// </summary>
    [Theory]
    [InlineData("caller", "sent by")]
    [InlineData("run", "Another run")]
    [InlineData("area", "Another area")]
    [InlineData("version", "expected version")]
    [InlineData("decision", "without the permission")]
    [InlineData("replay", "marked replayed")]
    public async Task The_contract_fails_a_module_that_leaves_a_check_out(string check, string failure)
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);

        var failed = await Should.ThrowAsync<WorkflowContractException>(() =>
            WorkflowCommandContract.VerifyAsync(new Forgetful(new Harness(this), check), Ct));

        failed.Failures.ShouldContain(f => f.Contains(failure, StringComparison.Ordinal));
    }

    private sealed class Forgetful(Harness real, string forgotten) : IWorkflowCommandHarness
    {
        private WorkflowContractCase _case = null!;

        public ModuleManifest Manifest => real.Manifest;
        public string ActionKey => real.ActionKey;
        public int ActionVersion => real.ActionVersion;
        public string EngineId => real.EngineId;

        public async Task<WorkflowContractCase> ArrangeAsync(CancellationToken ct) => _case = await real.ArrangeAsync(ct);

        public async Task<WorkflowContractReply> SendAsync(string callerId, WorkflowCommandEnvelope command, CancellationToken ct)
        {
            var right = _case.Command;
            switch (forgotten)
            {
                case "caller": callerId = EngineId; break;
                case "run": command = command with { RunId = right.RunId }; break;
                case "area": command = command with { Area = right.Area }; break;
                case "version" when command.ExpectedVersion == right.ExpectedVersion + 1:
                    command = command with { ExpectedVersion = right.ExpectedVersion };
                    break;
                case "decision" when command.Decision?.UserId == _case.Outsider:
                    command = command with { Decision = right.Decision };
                    break;
            }
            var reply = await real.SendAsync(callerId, command, ct);
            return forgotten == "replay" && reply.Response is { } response ? reply with { Response = response with { Replayed = false } } : reply;
        }

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => real.SnapshotAsync(record, ct);
        public Task RevokeDeciderAsync(WorkflowContractCase @case, CancellationToken ct) => real.RevokeDeciderAsync(@case, ct);
        public Task RevokeEngineAsync(WorkflowContractCase @case, CancellationToken ct) => real.RevokeEngineAsync(@case, ct);
    }

    [Fact]
    public async Task A_command_gets_the_same_answer_however_its_json_is_written_and_its_input_is_checked()
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);
        var harness = new Harness(this);
        var @case = await harness.ArrangeAsync(Ct);

        var tooLong = JsonDocument.Parse($$"""{"note":"{{new string('a', 21)}}"}""").RootElement;
        (await harness.SendAsync(Engine, @case.Command with { Input = tooLong }, Ct)).Status.ShouldBe(400);
        var unknown = JsonDocument.Parse("""{"other":1}""").RootElement;
        (await harness.SendAsync(Engine, @case.Command with { Input = unknown }, Ct)).Status.ShouldBe(400);

        var command = @case.Command with { Input = JsonDocument.Parse("""{"note":"ok"}""").RootElement };
        (await harness.SendAsync(Engine, command, Ct)).Status.ShouldBe(200);
        var spaced = command with { Input = JsonDocument.Parse("""{  "note" :  "ok" }""").RootElement };
        (await harness.SendAsync(Engine, spaced, Ct)).Response!.Replayed.ShouldBeTrue();
    }

    [Fact]
    public async Task With_no_identity_named_for_the_domain_every_command_is_refused()
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);
        var harness = new Harness(this);
        var @case = await harness.ArrangeAsync(Ct);
        _app.Configuration["Workflows:Domains:hr:ClientId"] = "";

        (await harness.SendAsync(Engine, @case.Command, Ct)).Status.ShouldBe(403);
    }

    private async Task<Guid> GrantAsync(string user, string permission, string scope)
    {
        var id = Guid.NewGuid();
        await _app.Services.GetRequiredService<IGrantRepository>().AddAsync(new AccessGrant(id, Tenant, user, permission,
            scope, null, null, GrantSources.Standing, DateTimeOffset.UtcNow, null), Ct);
        _app.Services.GetRequiredService<GrantCache>().Invalidate(Tenant, [user]);
        return id;
    }

    private async Task RevokeAsync(string user, Guid id)
    {
        await _app.Services.GetRequiredService<IGrantRepository>().RemoveAsync(Tenant, id, Ct);
        _app.Services.GetRequiredService<GrantCache>().Invalidate(Tenant, [user]);
    }

    private sealed class Harness(ProviderModuleTests host) : IWorkflowCommandHarness
    {
        private readonly Dictionary<(string User, string Permission), Guid> _grants = [];

        public ModuleManifest Manifest { get; } = ReadManifest();

        public string ActionKey => "approve";
        public int ActionVersion => 1;
        public string EngineId => Engine;

        public async Task<WorkflowContractCase> ArrangeAsync(CancellationToken ct)
        {
            await GrantOnceAsync(Engine, "leave.workflow.command", AccessScope.Tenant);
            await GrantOnceAsync(Decider, "leave.request.approve", "area:sales");

            string id = Guid.NewGuid().ToString("n"), other = Guid.NewGuid().ToString("n"), run = Guid.NewGuid().ToString("n");
            await SeedAsync(id, run, ct);
            await SeedAsync(other, Guid.NewGuid().ToString("n"), ct);

            var command = new WorkflowCommandEnvelope(Guid.NewGuid().ToString("n"), run, $"leave:request:{id}", "sales", 1,
                new(Decider, "task-1"));
            return new(command, $"leave:request:{other}", "finance", "omar");
        }

        public async Task<WorkflowContractReply> SendAsync(string callerId, WorkflowCommandEnvelope command, CancellationToken ct)
        {
            var id = command.Record.Split(':')[^1];
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/leave/workflow/requests/{id}/approve")
            {
                Content = JsonContent.Create(command)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(callerId));
            request.Headers.Add(TenancyNames.Header, Tenant);
            var response = await host._http.SendAsync(request, ct);
            return new((int)response.StatusCode, response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<WorkflowCommandResponse>(ct)
                : null);
        }

        public async Task<string> SnapshotAsync(string record, CancellationToken ct)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"/api/leave/test/requests/{record.Split(':')[^1]}");
            request.Headers.Add(TenancyNames.Header, Tenant);
            var response = await host._http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(ct);
        }

        public Task RevokeDeciderAsync(WorkflowContractCase @case, CancellationToken ct) => RevokeAsync(Decider, "leave.request.approve");

        public Task RevokeEngineAsync(WorkflowContractCase @case, CancellationToken ct) => RevokeAsync(Engine, "leave.workflow.command");

        private async Task SeedAsync(string id, string run, CancellationToken ct)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/leave/test/requests")
            {
                Content = JsonContent.Create(new { id, runId = run, area = "sales" })
            };
            request.Headers.Add(TenancyNames.Header, Tenant);
            (await host._http.SendAsync(request, ct)).EnsureSuccessStatusCode();
        }

        private async Task GrantOnceAsync(string user, string permission, string scope)
        {
            if (!_grants.ContainsKey((user, permission))) _grants[(user, permission)] = await host.GrantAsync(user, permission, scope);
        }

        private async Task RevokeAsync(string user, string permission)
        {
            if (_grants.Remove((user, permission), out var id)) await host.RevokeAsync(user, id);
        }

        // The manifest as the catalog has it, which is what a module's own test would pass.
        private static ModuleManifest ReadManifest() => new("leave", "Leave", "1.0.0", "leave")
        {
            Workflows = new(new("hr", new Dictionary<string, string> { ["en"] = "Leave", ["ar"] = "إجازة" }), "leave.workflow.command")
            {
                Actions =
                [
                    new("approve", 1, "request", "workflow/requests/{id}/approve",
                        new Dictionary<string, string>(), [new("approved", new Dictionary<string, string>())])
                    { DecisionPermission = "leave.request.approve", DecisionRequired = true }
                ]
            }
        };
    }
}
