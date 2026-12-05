using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Workflows;
using soft.square.net.WebApi.Modularity;
using soft.square.net.WebApi.Workflows;

namespace soft.square.net.WebApi.Tests.Workflows;

/// <summary>What a manifest may declare for workflows: checked at upload, and its routes at activation.</summary>
public sealed class WorkflowDeclarationTests : IDisposable
{
    private readonly string _package = Directory.CreateTempSubdirectory("workflow-package-").FullName;

    private static readonly Dictionary<string, string> Titles = new() { ["en"] = "Leave", ["ar"] = "إجازة" };

    public void Dispose() => Directory.Delete(_package, recursive: true);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static WorkflowActionDefinition Action(string key = "approve", string path = "workflow/requests/{id}/approve") =>
        new(key, 1, "request", path, Titles, [new("approved", Titles)])
        {
            DecisionPermission = "leave.approve",
            DecisionRequired = true,
            InputSchema = Json("""{"type":"object","properties":{"note":{"type":"string"}}}""")
        };

    private static WorkflowEventDefinition Event(string key = "submitted", string path = "workflow/requests/{id}/submitted") =>
        new(key, 1, "request", WorkflowEventKinds.Start, path, Titles)
        {
            PayloadSchema = Json("""{"type":"object","properties":{"reason":{"type":"string"}}}""")
        };

    private static ModuleWorkflows Declaration() => new(new("hr", Titles), "leave.command")
    {
        RecordTypes = [new("request", Titles)],
        Actions = [Action()],
        Events = [Event()]
    };

    private static ModuleManifest Manifest(ModuleWorkflows? workflows, string prefix = "leave") =>
        new("leave", "Leave", "1.0.0", prefix)
        {
            Permissions = [new("leave.command"), new("leave.approve")],
            Workflows = workflows
        };

    private ModuleWorkflows? Accept(ModuleWorkflows? workflows, string prefix = "leave") =>
        ModuleWorkflowRules.Accept(Manifest(workflows, prefix), _package);

    private string Refused(ModuleWorkflows workflows, string prefix = "leave") =>
        Should.Throw<ModuleException>(() => Accept(workflows, prefix)).Message;

    [Fact]
    public void An_approvers_path_is_kept_and_is_the_modules_own_unshared_and_for_a_decision()
    {
        var approvers = Action() with { ApproversPath = "workflow/requests/{id}/approvers" };
        Accept(Declaration() with { Actions = [approvers] })!.Action("approve", 1)!.ApproversPath
            .ShouldBe("workflow/requests/{id}/approvers");

        Refused(Declaration() with { Actions = [approvers with { ApproversPath = "../content/approvers" }] })
            .ShouldContain("approvers path");
        Refused(Declaration() with { Actions = [approvers with { ApproversPath = approvers.Path }] })
            .ShouldContain("has the path");
        Refused(Declaration() with { Actions = [approvers with { ApproversPath = Event().ConfirmPath }] })
            .ShouldContain("has the path");
        Refused(Declaration() with { Actions = [approvers with { DecisionPermission = null, DecisionRequired = false }] })
            .ShouldContain("needs decisionPermission");
    }

    [Fact]
    public void A_module_that_declares_nothing_is_unchanged() => Accept(null, prefix: "other-prefix").ShouldBeNull();

    [Fact]
    public void A_complete_declaration_is_kept_as_a_copy()
    {
        var declared = Declaration();
        var kept = Accept(declared).ShouldNotBeNull();
        kept.ShouldNotBeSameAs(declared);
        kept.Action("approve", 1)!.Path.ShouldBe("workflow/requests/{id}/approve");
        kept.Action("approve", 1)!.InputSchema!.Value.GetProperty("type").GetString().ShouldBe("object");
        kept.Event("submitted", 1)!.Kind.ShouldBe(WorkflowEventKinds.Start);
        kept.Event("submitted", 1)!.PayloadSchema!.Value.GetProperty("type").GetString().ShouldBe("object");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/api/content/posts")]
    [InlineData("//evil.example/x")]
    [InlineData("https://evil.example/x")]
    [InlineData("../content/posts")]
    [InlineData("workflow/../../content/posts")]
    [InlineData("workflow/./approve")]
    [InlineData("workflow/%2e%2e/content")]
    [InlineData("workflow/%2f")]
    [InlineData("workflow\\approve")]
    [InlineData("workflow/approve?x=1")]
    [InlineData("workflow/approve#x")]
    [InlineData("workflow//approve")]
    [InlineData("workflow/approve/")]
    [InlineData("workflow/{id}/{id}")]
    [InlineData("workflow/{other}")]
    [InlineData("workflow/a{id}")]
    [InlineData("workflow/{**path}")]
    [InlineData("workflow/a b")]
    [InlineData("user@host")]
    [InlineData("workflow/approve\n")]
    public void An_action_path_that_is_not_a_plain_route_of_the_module_is_refused(string path) =>
        Refused(Declaration() with { Actions = [Action(path: path)] }).ShouldContain("path");

    public static TheoryData<string, Func<ModuleWorkflows, ModuleWorkflows>> Bad => new()
    {
        { "domain key", w => w with { Domain = new("HR", Titles) } },
        { "domain key", w => w with { Domain = new("a:b", Titles) } },
        { "newsroom", w => w with { Domain = new("newsroom", Titles) } },
        { "the domain", w => w with { Domain = new("hr", new Dictionary<string, string> { ["en"] = "HR" }) } },
        { "commandPermission", w => w with { CommandPermission = "content.unit.assign" } },
        { "commandPermission", w => w with { CommandPermission = "platform.modules.manage" } },
        { "record types", w => w with { RecordTypes = [] } },
        { "Record type", w => w with { RecordTypes = [new("Request", Titles)] } },
        { "more than once", w => w with { RecordTypes = [new("request", Titles), new("request", Titles)] } },
        { "not declared", w => w with { Actions = [Action() with { RecordType = "payslip" }] } },
        { "more than once", w => w with { Actions = [Action(), Action(path: "workflow/other")] } },
        { "another action has the path", w => w with { Actions = [Action(), Action("reject", "Workflow/Requests/{id}/Approve")] } },
        { "version", w => w with { Actions = [Action() with { Version = 0 }] } },
        { "outcomes", w => w with { Actions = [Action() with { Outcomes = [] }] } },
        { "outcome", w => w with { Actions = [Action() with { Outcomes = [new("a", Titles), new("a", Titles)] }] } },
        { "input schema", w => w with { Actions = [Action() with { InputSchema = Json("""{"type":"object","properties":{"x":{"type":"object"}}}""") }] } },
        { "decisionPermission", w => w with { Actions = [Action() with { DecisionPermission = "content.post.publish" }] } },
        { "required decision", w => w with { Actions = [Action() with { DecisionPermission = null }] } },
        { "not declared", w => w with { Events = [Event() with { RecordType = "payslip" }] } },
        { "more than once", w => w with { Events = [Event(), Event(path: "workflow/other")] } },
        { "version", w => w with { Events = [Event() with { Version = 0 }] } },
        { "key", w => w with { Events = [Event("Submitted")] } },
        { "kind", w => w with { Events = [Event() with { Kind = "Start" }] } },
        { "kind", w => w with { Events = [Event() with { Kind = null! }] } },
        { "confirm path", w => w with { Events = [Event(path: "../content/posts")] } },
        { "confirm path", w => w with { Events = [Event(path: "https://evil.example/x")] } },
        { "has the path", w => w with { Events = [Event(path: "workflow/requests/{id}/approve")] } },
        { "has the path", w => w with { Events = [Event(), Event("withdrawn", "WORKFLOW/requests/{id}/submitted")] } },
        { "payload schema", w => w with { Events = [Event() with { PayloadSchema = Json("""{"type":"object","properties":{"x":{"type":"object"}}}""") }] } },
        { "At most", w => w with { Events = [.. Enumerable.Range(0, 51).Select(i => Event($"e{i}", $"workflow/e{i}"))] } },
        { "Titles of event", w => w with { Events = [Event() with { Titles = new Dictionary<string, string>() }] } },
        { "events", w => w with { Events = null! } },
        { "Default workflow", w => w with { DefaultWorkflows = ["../outside.json"] } },
        { "Default workflow", w => w with { DefaultWorkflows = ["/etc/x.json"] } },
        { "Default workflow", w => w with { DefaultWorkflows = ["a.txt"] } },
        { "not in the package", w => w with { DefaultWorkflows = ["missing.json"] } },
    };

    [Theory]
    [MemberData(nameof(Bad))]
    public void A_bad_declaration_is_refused(string says, Func<ModuleWorkflows, ModuleWorkflows> change) =>
        Refused(change(Declaration())).ShouldContain(says);

    [Fact]
    public void A_notice_has_one_type_per_module_and_the_engines_pattern_matches_it()
    {
        WorkflowSignal.TypeOf("leave").ShouldBe("leave.workflow-signal.v1");
        IntegrationTypes.Matches(WorkflowSignal.Pattern, WorkflowSignal.TypeOf("leave")).ShouldBeTrue();
        IntegrationTypes.Matches(WorkflowSignal.Pattern, "leave.workflow-signal.v2").ShouldBeFalse();
    }

    [Fact]
    public void A_provider_serves_its_api_under_its_own_id() =>
        Refused(Declaration(), prefix: "admin").ShouldContain("route prefix");

    [Theory]
    [InlineData("[1,2]")]
    [InlineData("not json")]
    public void A_default_workflow_must_be_a_json_object(string content)
    {
        File.WriteAllText(Path.Combine(_package, "w.json"), content);
        Refused(Declaration() with { DefaultWorkflows = ["w.json"] }).ShouldContain("w.json");
    }

    [Fact]
    public void A_default_workflow_has_a_size_limit()
    {
        File.WriteAllText(Path.Combine(_package, "w.json"), $"{{\"x\":\"{new string('a', ModuleWorkflowRules.MaxDefinitionBytes)}\"}}");
        Refused(Declaration() with { DefaultWorkflows = ["w.json"] }).ShouldContain("larger");
    }

    private static IReadOnlyList<RouteEndpoint> Routes(Action<IEndpointRouteBuilder> map)
    {
        var app = WebApplication.CreateBuilder().Build();
        map(app.MapGroup("/api/leave"));
        return ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().ToList();
    }

    // The runtime maps module routes under /api/{prefix}; the declared path is relative to that.
    private static void CheckRoutes(Action<IEndpointRouteBuilder> map) =>
        ModuleWorkflowRules.ValidateRoutes("leave", "/api/leave", Declaration() with { Events = [] }, Routes(map));

    [Fact]
    public void Activation_refuses_an_event_without_a_confirm_route_of_its_own()
    {
        static void Check(Action<IEndpointRouteBuilder> confirm) =>
            ModuleWorkflowRules.ValidateRoutes("leave", "/api/leave", Declaration(), Routes(r =>
            {
                r.MapPost("/workflow/requests/{id}/approve", () => 1);
                confirm(r);
            }));

        Check(r => r.MapPost("/workflow/requests/{id}/submitted", () => 1));
        Should.Throw<ModuleException>(() => Check(_ => { })).Message.ShouldContain("event 'submitted'");
        Should.Throw<ModuleException>(() => Check(r => r.MapGet("/workflow/requests/{id}/submitted", () => 1)));
        Should.Throw<ModuleException>(() => Check(r => r.MapPost("/workflow/requests/{id}/submitted", () => 1).AllowAnonymous()))
            .Message.ShouldContain("anonymous");
    }

    [Fact]
    public void Activation_accepts_an_action_the_module_maps() =>
        CheckRoutes(r => r.MapPost("/workflow/requests/{id:int}/approve", () => 1));

    [Fact]
    public void Activation_refuses_an_action_without_its_post_route()
    {
        Should.Throw<ModuleException>(() => CheckRoutes(_ => { }));
        Should.Throw<ModuleException>(() => CheckRoutes(r => r.MapGet("/workflow/requests/{id}/approve", () => 1)));
        Should.Throw<ModuleException>(() => CheckRoutes(r => r.MapPost("/workflow/requests/all/approve", () => 1)));
        Should.Throw<ModuleException>(() => CheckRoutes(r => r.MapPost("/workflow/{**path}", () => 1)));
        Should.Throw<ModuleException>(() =>
            CheckRoutes(r => r.MapPost("/workflow/requests/{id}/approve", () => 1).AllowAnonymous()))
            .Message.ShouldContain("anonymous");
    }

    private static ConfiguredWorkflowIdentities Identities(params (string Key, string Value)[] settings) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value)).Build());

    [Fact]
    public void A_domain_has_no_identity_until_the_host_names_one()
    {
        Identities().ClientIdOf("hr").ShouldBeNull();
        Identities(("Workflows:Domains:hr:ClientId", " ")).ClientIdOf("hr").ShouldBeNull();
        Identities(("Workflows:Domains:hr:ClientId", "workflow-hr")).ClientIdOf("hr").ShouldBe("workflow-hr");
    }

    [Fact]
    public void An_identity_shared_between_domains_is_none()
    {
        var identities = Identities(("Workflows:Domains:hr:ClientId", "workflow-x"), ("Workflows:Domains:finance:ClientId", "Workflow-X"));
        identities.ClientIdOf("hr").ShouldBeNull();
        identities.ClientIdOf("finance").ShouldBeNull();
    }

    [Fact]
    public void Only_the_newsroom_may_use_the_newsrooms_client()
    {
        Identities(("Workflows:Domains:hr:ClientId", "elsa-workflows")).ClientIdOf("hr").ShouldBeNull();
        Identities(("Workflows:Domains:hr:ClientId", "engine"), ("Identity:ElsaClient:ClientId", "engine")).ClientIdOf("hr").ShouldBeNull();
        Identities(("Workflows:Domains:newsroom:ClientId", "elsa-workflows")).ClientIdOf("newsroom").ShouldBe("elsa-workflows");
    }
}
