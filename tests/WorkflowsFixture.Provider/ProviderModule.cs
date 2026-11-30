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

/// <summary>A leave module with one workflow action, keeping its records in memory.</summary>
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
                    InputSchema = Schema("""{"type":"object","properties":{"note":{"type":"string","maxLength":20}}}""")
                }
            ],
            DefaultWorkflows = ["Workflows/leave-request.v1.json"]
        }
    };

    public ModuleManifest Manifest => Declared;

    public void ConfigureServices(IServiceCollection services, IConfiguration settings)
    {
        services.AddSingleton<LeaveStore>();
        services.AddScoped<WorkflowCommandGuard>();
    }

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

/// <summary>Stands in for a table with a unique key on the command id and a version column.</summary>
public sealed class LeaveStore : IWorkflowCommandRecords
{
    public ConcurrentDictionary<string, LeaveRequest> Requests { get; } = new();
    public ConcurrentDictionary<string, AppliedWorkflowCommand> Applied { get; } = new();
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

        app.MapPost("/test/requests", (Seed seed, LeaveStore store) =>
        {
            store.Requests[seed.Id] = new LeaveRequest { RunId = seed.RunId, Area = seed.Area };
            return Results.NoContent();
        }).AllowAnonymous();

        app.MapGet("/test/requests/{id}", (string id, LeaveStore store) =>
            Results.Text(store.Requests.TryGetValue(id, out var r) ? $"{r.Version}/{r.Approvals}" : "none")).AllowAnonymous();
    }
}
