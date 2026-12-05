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
/// the provider catalog while active, and its action and events held to their contracts through its real routes.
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
        provider.Workflows.Events.Select(e => (e.Key, e.Kind, e.ConfirmPath)).ShouldBe(
        [
            ("submitted", WorkflowEventKinds.Start, "workflow/requests/{id}/submitted"),
            ("withdrawn", WorkflowEventKinds.Signal, "workflow/requests/{id}/withdrawn")
        ]);
        provider.Workflows.Event("submitted", 1)!.PayloadSchema!.Value.GetProperty("properties").TryGetProperty("reason", out _).ShouldBeTrue();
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

    [Fact]
    public async Task Another_domains_client_is_refused_even_with_the_same_grant()
    {
        const string Finance = "workflow-finance";
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);
        _app.Configuration["Workflows:Domains:finance:ClientId"] = Finance;
        await GrantAsync(Finance, "leave.workflow.command", AccessScope.Tenant);
        var commands = new Harness(this);
        var @case = await commands.ArrangeAsync(Ct); // grants hr's client and the decider
        var events = new EventHarness(this, "submitted");
        var happening = await events.ArrangeAsync(Ct);
        var confirm = new WorkflowEventConfirmRequest(happening.Notice.Occurrence, "run-1", happening.Notice.Record,
            happening.Notice.Area);
        var before = await commands.SnapshotAsync(@case.Command.Record, Ct);

        (await commands.SendAsync(Finance, @case.Command, Ct)).Status.ShouldBe(403);
        (await events.SendAsync(Finance, confirm, Ct)).Status.ShouldBe(403);
        (await CatalogAsync(Finance)).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // a command client is not listed
        (await commands.SnapshotAsync(@case.Command.Record, Ct)).ShouldBe(before);

        (await commands.SendAsync(Engine, @case.Command, Ct)).Status.ShouldBe(200);
        (await events.SendAsync(Engine, confirm, Ct)).Confirmation.ShouldNotBeNull();
    }

    [Theory]
    [InlineData("submitted")]
    [InlineData("withdrawn")]
    public async Task The_providers_events_meet_the_confirm_contract(string happening)
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);

        await WorkflowEventContract.VerifyAsync(new EventHarness(this, happening), Ct);
    }

    /// <summary>The event kit has to catch a module that leaves a check out, made the same way as above.</summary>
    [Theory]
    [InlineData("submitted", "caller", "asked by")]
    [InlineData("submitted", "occurrence", "did not raise")]
    [InlineData("submitted", "area", "Another area")]
    [InlineData("submitted", "record", "Another record")]
    [InlineData("submitted", "rebinding", "first run id")]
    [InlineData("submitted", "definition", "names the workflow definition")]
    [InlineData("submitted", "payload", "payload schema")]
    [InlineData("withdrawn", "run", "another run")]
    [InlineData("withdrawn", "occurrence", "did not raise")]
    public async Task The_contract_fails_a_module_that_confirms_too_much(string happening, string check, string failure)
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);

        var failed = await Should.ThrowAsync<WorkflowContractException>(() =>
            WorkflowEventContract.VerifyAsync(new Gullible(new EventHarness(this, happening), check), Ct));

        failed.Failures.ShouldContain(f => f.Contains(failure, StringComparison.Ordinal),
            string.Join(Environment.NewLine, failed.Failures));
    }

    [Fact]
    public async Task A_confirmed_start_binds_the_run_that_commands_are_checked_against()
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);
        var events = new EventHarness(this, "submitted");
        var @case = await events.ArrangeAsync(Ct);
        var commands = new Harness(this);
        await commands.ArrangeAsync(Ct); // grants the engine and the decider
        var command = new WorkflowCommandEnvelope("command-1", "run-1", @case.Notice.Record, @case.Notice.Area, 1,
            new(Decider, "task-1"));

        (await commands.SendAsync(Engine, command, Ct)).Status.ShouldBe(403); // no run is stored yet

        var request = new WorkflowEventConfirmRequest(@case.Notice.Occurrence, "run-1", @case.Notice.Record, @case.Notice.Area);
        var confirmed = (await events.SendAsync(Engine, request, Ct)).Confirmation.ShouldNotBeNull();
        confirmed.RunId.ShouldBe("run-1");
        confirmed.Definition.ShouldBe("leave-request");
        confirmed.Payload!.Value.GetProperty("reason").GetString().ShouldBe("holiday");

        (await commands.SendAsync(Engine, command, Ct)).Status.ShouldBe(200);
        (await events.SendAsync(Engine, request with { RunId = "run id" }, Ct)).Status.ShouldBe(400);
        _app.Configuration["Workflows:Domains:hr:ClientId"] = "";
        (await events.SendAsync(Engine, request, Ct)).Status.ShouldBe(403);
    }

    /// <summary>Makes the real module behave as one that does not look: what it would refuse is put right first.</summary>
    private sealed class Gullible(EventHarness real, string forgotten) : IWorkflowEventHarness
    {
        private WorkflowEventContractCase _case = null!;

        public ModuleManifest Manifest => real.Manifest;
        public string EventKey => real.EventKey;
        public int EventVersion => real.EventVersion;
        public string EngineId => real.EngineId;

        public async Task<WorkflowEventContractCase> ArrangeAsync(CancellationToken ct) => _case = await real.ArrangeAsync(ct);

        public async Task<WorkflowEventReply> SendAsync(string callerId, WorkflowEventConfirmRequest request, CancellationToken ct)
        {
            var offered = request.RunId;
            var notice = _case.Notice;
            request = forgotten switch
            {
                "occurrence" => request with { Occurrence = notice.Occurrence },
                "area" => request with { Area = notice.Area },
                "record" => request with { Record = notice.Record },
                "run" => request with { RunId = _case.RunId! },
                _ => request
            };
            var reply = await real.SendAsync(forgotten == "caller" ? EngineId : callerId, request, ct);
            if (reply.Confirmation is not { } answer) return reply;
            return reply with
            {
                Confirmation = forgotten switch
                {
                    "rebinding" => answer with { RunId = offered },
                    "definition" => answer with { Definition = null },
                    "payload" => answer with { Payload = JsonSerializer.SerializeToElement(new { other = 1 }) },
                    _ => answer
                }
            };
        }

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => real.SnapshotAsync(record, ct);
        public Task RevokeEngineAsync(WorkflowEventContractCase @case, CancellationToken ct) => real.RevokeEngineAsync(@case, ct);
    }

    private sealed class EventHarness(ProviderModuleTests host, string happening) : IWorkflowEventHarness
    {
        private Guid? _grant;

        public ModuleManifest Manifest { get; } = ReadEvents();

        public string EventKey => happening;
        public int EventVersion => 1;
        public string EngineId => Engine;

        private bool Starts => happening == "submitted";

        public async Task<WorkflowEventContractCase> ArrangeAsync(CancellationToken ct)
        {
            _grant ??= await host.GrantAsync(Engine, "leave.workflow.command", AccessScope.Tenant);

            string id = Guid.NewGuid().ToString("n"), other = Guid.NewGuid().ToString("n"), occurrence = Guid.NewGuid().ToString("n");
            var run = Starts ? null : Guid.NewGuid().ToString("n");
            await host.PostTestAsync("requests", new { id, runId = run, area = "sales" }, ct);
            await host.PostTestAsync("requests",
                new { id = other, runId = Starts ? null : Guid.NewGuid().ToString("n"), area = "sales" }, ct);
            await host.PostTestAsync("occurrences", new { occurrence, requestId = id, @event = happening }, ct);

            return new(new(happening, 1, $"leave:request:{id}", "sales", occurrence), run, $"leave:request:{other}", "finance");
        }

        public async Task<WorkflowEventReply> SendAsync(string callerId, WorkflowEventConfirmRequest request, CancellationToken ct)
        {
            var id = request.Record.Split(':')[^1];
            var message = new HttpRequestMessage(HttpMethod.Post, $"/api/leave/workflow/requests/{id}/{happening}")
            {
                Content = JsonContent.Create(request)
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(callerId));
            message.Headers.Add(TenancyNames.Header, Tenant);
            var response = await host._http.SendAsync(message, ct);
            return new((int)response.StatusCode, response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<WorkflowEventConfirmation>(ct)
                : null);
        }

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => host.SnapshotAsync(record, ct);

        public async Task RevokeEngineAsync(WorkflowEventContractCase @case, CancellationToken ct)
        {
            if (_grant is { } id) await host.RevokeAsync(Engine, id);
            _grant = null;
        }

        private static ModuleManifest ReadEvents()
        {
            var titles = new Dictionary<string, string>();
            using var schema = JsonDocument.Parse("""{"type":"object","properties":{"reason":{"type":"string","maxLength":50}}}""");
            return new("leave", "Leave", "1.0.0", "leave")
            {
                Workflows = new(new("hr", titles), "leave.workflow.command")
                {
                    Events =
                    [
                        new("submitted", 1, "request", WorkflowEventKinds.Start, "workflow/requests/{id}/submitted", titles)
                        {
                            PayloadSchema = schema.RootElement.Clone()
                        },
                        new("withdrawn", 1, "request", WorkflowEventKinds.Signal, "workflow/requests/{id}/withdrawn", titles)
                    ]
                }
            };
        }
    }

    [Fact]
    public async Task The_providers_approvers_route_meets_the_approvers_contract_and_may_refuse_an_answer()
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);
        var harness = new ApproversHarness(this);

        await WorkflowApproversContract.VerifyAsync(harness, Ct);

        var @case = await harness.ArrangeAsync(Ct);
        var asked = new WorkflowApproversRequest(@case.RunId, @case.Record, @case.Area);
        var answer = (await harness.SendAsync(Engine, asked, Ct)).Approvers.ShouldNotBeNull();
        answer.Levels.Single().Single().ShouldBe("area:sales");
        var rule = answer.ToRule(harness.Manifest.Workflows!.Action("approve", 1)!).ShouldNotBeNull();
        rule.Permission.ShouldBe("leave.request.approve");

        (await harness.SendAsync(Engine, asked with { UserId = "someone", Choice = "approve" }, Ct)).Approvers!.Refused.ShouldBeFalse();
        (await harness.SendAsync(Engine, asked with { UserId = "someone", Choice = "too-much" }, Ct)).Approvers!.Refused.ShouldBeTrue();
        (await harness.SendAsync(Engine, asked with { UserId = "someone" }, Ct)).Status.ShouldBe(400);
    }

    [Theory]
    [InlineData("caller", "workflow-contract-stranger")]
    [InlineData("record", "Another record")]
    [InlineData("excluded", "does not exclude")]
    public async Task The_approvers_contract_fails_a_module_that_answers_too_much(string check, string failure)
    {
        await InstallAsync();
        await Runtime.ActivateAsync("leave", Ct);

        var failed = await Should.ThrowAsync<WorkflowContractException>(() =>
            WorkflowApproversContract.VerifyAsync(new ApproversHarness(this, check), Ct));

        failed.Failures.ShouldContain(f => f.Contains(failure, StringComparison.Ordinal),
            string.Join(Environment.NewLine, failed.Failures));
    }

    /// <summary>The fixture's route; with <paramref name="forgotten"/> it behaves as a module that does not look.</summary>
    private sealed class ApproversHarness(ProviderModuleTests host, string? forgotten = null) : IWorkflowApproversHarness
    {
        private Guid? _grant;
        private WorkflowApproversContractCase _case = null!;

        public ModuleManifest Manifest { get; } = Read();

        public string ActionKey => "approve";
        public int ActionVersion => 1;
        public string EngineId => Engine;

        public async Task<WorkflowApproversContractCase> ArrangeAsync(CancellationToken ct)
        {
            _grant ??= await host.GrantAsync(Engine, "leave.workflow.command", AccessScope.Tenant);
            string id = Guid.NewGuid().ToString("n"), other = Guid.NewGuid().ToString("n"), run = Guid.NewGuid().ToString("n");
            await host.PostTestAsync("requests", new { id, runId = run, area = "sales" }, ct);
            await host.PostTestAsync("requests", new { id = other, runId = Guid.NewGuid().ToString("n"), area = "sales" }, ct);
            return _case = new($"leave:request:{id}", run, "sales", $"leave:request:{other}", "finance", ["leave-requester"]);
        }

        public async Task<WorkflowApproversReply> SendAsync(string callerId, WorkflowApproversRequest request, CancellationToken ct)
        {
            if (forgotten == "caller") callerId = Engine;
            if (forgotten == "record" && request.Record != _case.Record)
                request = request with { Record = _case.Record };
            var id = request.Record.Split(':')[^1];
            var message = new HttpRequestMessage(HttpMethod.Post, $"/api/leave/workflow/requests/{id}/approvers")
            {
                Content = JsonContent.Create(request)
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token(callerId));
            message.Headers.Add(TenancyNames.Header, Tenant);
            var response = await host._http.SendAsync(message, ct);
            var answer = response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<WorkflowApproversResponse>(ct)
                : null;
            if (forgotten == "excluded" && answer is not null) answer = answer with { Excluded = [] };
            return new((int)response.StatusCode, answer);
        }

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => host.SnapshotAsync(record, ct);

        public async Task RevokeEngineAsync(WorkflowApproversContractCase @case, CancellationToken ct)
        {
            if (_grant is { } id) await host.RevokeAsync(Engine, id);
            _grant = null;
        }

        private static ModuleManifest Read()
        {
            var titles = new Dictionary<string, string>();
            return new("leave", "Leave", "1.0.0", "leave")
            {
                Workflows = new(new("hr", titles), "leave.workflow.command")
                {
                    Actions =
                    [
                        new("approve", 1, "request", "workflow/requests/{id}/approve", titles, [])
                        {
                            DecisionPermission = "leave.request.approve",
                            ApproversPath = "workflow/requests/{id}/approvers"
                        }
                    ]
                }
            };
        }
    }

    private async Task PostTestAsync(string what, object body, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/leave/test/{what}") { Content = JsonContent.Create(body) };
        request.Headers.Add(TenancyNames.Header, Tenant);
        (await _http.SendAsync(request, ct)).EnsureSuccessStatusCode();
    }

    private async Task<string> SnapshotAsync(string record, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/api/leave/test/requests/{record.Split(':')[^1]}");
        request.Headers.Add(TenancyNames.Header, Tenant);
        var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct);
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

        public Task<string> SnapshotAsync(string record, CancellationToken ct) => host.SnapshotAsync(record, ct);

        public Task RevokeDeciderAsync(WorkflowContractCase @case, CancellationToken ct) => RevokeAsync(Decider, "leave.request.approve");

        public Task RevokeEngineAsync(WorkflowContractCase @case, CancellationToken ct) => RevokeAsync(Engine, "leave.workflow.command");

        private Task SeedAsync(string id, string run, CancellationToken ct) =>
            host.PostTestAsync("requests", new { id, runId = run, area = "sales" }, ct);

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
