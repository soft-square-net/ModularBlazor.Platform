using System.Collections.Concurrent;
using System.Text.Json;
using Carter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Workflows;

namespace soft.square.net.WorkflowsFixture.Provider;

/// <summary>A leave module with one workflow action and two events, keeping its records in memory.</summary>
public sealed class ProviderModule : IRuntimeModule
{
    public const string Command = "leave.workflow.command";
    public const string Approve = "leave.request.approve";

    private static readonly Dictionary<string, string> Titles = new() { ["en"] = "Leave", ["ar"] = "إجازة" };

    internal static readonly ModuleManifest Declared = new("leave", "Leave", "1.0.0", "leave")
    {
        Permissions = [new(Command, "Send workflow commands."), new(Approve, "Approve leave requests.")],
        Workflows = new(new("hr", Titles), Command)
        {
            RecordTypes = [new("request", Titles)],
            Actions =
            [
                new("approve", 1, "request", "workflow/requests/{id}/approve", Titles, [new("approved", Titles)])
                {
                    DecisionPermission = Approve,
                    DecisionRequired = true,
                    ApproversPath = "workflow/requests/{id}/approvers",
                    InputSchema = Schema("""{"type":"object","properties":{"note":{"type":"string","maxLength":20}}}""")
                }
            ],
            Events =
            [
                new("submitted", 1, "request", WorkflowEventKinds.Start, "workflow/requests/{id}/submitted", Titles)
                {
                    PayloadSchema = Schema("""{"type":"object","properties":{"reason":{"type":"string","maxLength":50}}}""")
                },
                new("withdrawn", 1, "request", WorkflowEventKinds.Signal, "workflow/requests/{id}/withdrawn", Titles)
            ],
            DefaultWorkflows = ["Workflows/leave-request.v1.json"]
        }
    };

    public ModuleManifest Manifest => Declared;

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
        services.AddSingleton<LeaveStore>();
        services.AddScoped<WorkflowCommandGuard>();
        services.AddScoped<WorkflowEventGuard>();
        services.AddScoped<WorkflowApproversGuard>();
    }

    /// <summary>Who the fixture never lets decide.</summary>
    public const string Requester = "leave-requester";

    private static JsonElement Schema(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

public sealed class LeaveRequest
{
    public string? RunId { get; set; }
    public string Area { get; set; } = "";
    public long Version { get; set; } = 1;
    public int Approvals { get; set; }
}

/// <summary>A happening the module announced, and for a start the run it was given.</summary>
public sealed class LeaveOccurrence
{
    public string RequestId { get; init; } = "";
    public string Event { get; init; } = "";
    public string? RunId { get; set; }
}

/// <summary>Stands in for a table with a unique key on the command id and a version column.</summary>
public sealed class LeaveStore : IWorkflowCommandRecords
{
    public ConcurrentDictionary<string, LeaveRequest> Requests { get; } = new();
    public ConcurrentDictionary<string, AppliedWorkflowCommand> Applied { get; } = new();
    public ConcurrentDictionary<string, LeaveOccurrence> Occurrences { get; } = new();
    public Lock Save { get; } = new();

    public Task<AppliedWorkflowCommand?> FindAppliedAsync(string commandId, CancellationToken ct) =>
        Task.FromResult(Applied.GetValueOrDefault(commandId));

    public Task<WorkflowRecordState?> FindRecordAsync(RunRecordRef record, CancellationToken ct) =>
        Task.FromResult(Requests.TryGetValue(record.Id, out var r)
            ? new WorkflowRecordState(r.RunId, r.Area, [$"area:{r.Area}"])
            : null);
}

public sealed class LeaveRoutes : ICarterModule
{
    public sealed record Seed(string Id, string? RunId, string Area);

    public sealed record Happened(string Occurrence, string RequestId, string Event);

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/workflow/requests/{id}/approve", async (string id, WorkflowCommandEnvelope command,
                WorkflowCommandGuard guard, LeaveStore store, CancellationToken ct) =>
            {
                var check = await guard.CheckAsync(ProviderModule.Declared, new("approve", 1, id, command), store, ct);
                if (check.Refusal is { } refusal) return refusal.ToResult();
                if (check.Replay is { } replay) return Results.Ok(replay);
                var accepted = check.Accepted!;

                // The module's own part: the expected version, and the change saved together with the command.
                lock (store.Save)
                {
                    if (store.Applied.TryGetValue(command.CommandId, out var done))
                        return done.RequestHash == accepted.RequestHash
                            ? Results.Ok(done.Response with { Replayed = true })
                            : Results.Conflict();
                    var request = store.Requests[accepted.Record.Id];
                    if (request.Version != command.ExpectedVersion) return Results.Conflict();
                    request.Version++;
                    request.Approvals++;
                    var response = new WorkflowCommandResponse("approved", request.Version);
                    store.Applied[command.CommandId] = new(accepted.RequestHash, response);
                    return Results.Ok(response);
                }
            })
            .RequirePermission(ProviderModule.Command);

        app.MapPost("/workflow/requests/{id}/approvers", async (string id, WorkflowApproversRequest request,
                WorkflowApproversGuard guard, LeaveStore store, CancellationToken ct) =>
            {
                var check = await guard.CheckAsync(ProviderModule.Declared, new("approve", 1, id, request), store, ct);
                if (check.Refusal is { } refusal) return refusal.ToResult();
                var accepted = check.Accepted!;
                // The module's own part: who is near, who is kept out, and a choice it refuses.
                return Results.Ok(accepted.Answer([[.. accepted.State.Scopes]], excluded: [ProviderModule.Requester],
                    refused: request.Choice == "too-much"));
            })
            .RequirePermission(ProviderModule.Command);

        MapConfirm(app, "submitted");
        MapConfirm(app, "withdrawn");

        app.MapPost("/test/occurrences", (Happened happened, LeaveStore store) =>
        {
            store.Occurrences[happened.Occurrence] = new() { RequestId = happened.RequestId, Event = happened.Event };
            return Results.NoContent();
        }).AllowAnonymous();

        app.MapPost("/test/requests", (Seed seed, LeaveStore store) =>
        {
            store.Requests[seed.Id] = new LeaveRequest { RunId = seed.RunId, Area = seed.Area };
            return Results.NoContent();
        }).AllowAnonymous();

        app.MapGet("/test/requests/{id}", (string id, LeaveStore store) =>
            Results.Text(store.Requests.TryGetValue(id, out var r) ? $"{r.Version}/{r.Approvals}/{r.RunId}" : "none")).AllowAnonymous();
    }

    private static void MapConfirm(IEndpointRouteBuilder app, string key) =>
        app.MapPost($"/workflow/requests/{{id}}/{key}", async (string id, WorkflowEventConfirmRequest request,
                WorkflowEventGuard guard, LeaveStore store, CancellationToken ct) =>
            {
                var check = await guard.CheckAsync(ProviderModule.Declared, new(key, 1, id, request), store, ct);
                if (check.Refusal is { } refusal) return refusal.ToResult();
                var accepted = check.Accepted!;
                var starts = accepted.Event.Kind == WorkflowEventKinds.Start;

                // The module's own part: only what it raised, and for a start one run, saved on both in one go.
                lock (store.Save)
                {
                    if (!store.Occurrences.TryGetValue(request.Occurrence, out var happened)
                        || happened.RequestId != accepted.Record.Id || happened.Event != key)
                        return WorkflowRefusal.NotConfirmed.ToResult();
                    var record = store.Requests[accepted.Record.Id];
                    if (starts && happened.RunId is null) happened.RunId = record.RunId = request.RunId;
                    return Results.Ok(new WorkflowEventConfirmation(starts ? happened.RunId! : request.RunId,
                        accepted.Record.ToString(), record.Area,
                        starts ? "leave-request" : null,
                        starts ? JsonSerializer.SerializeToElement(new { reason = "holiday" }) : null));
                }
            })
            .RequirePermission(ProviderModule.Command);
}
