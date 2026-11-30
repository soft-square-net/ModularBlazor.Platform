using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Workflows;

namespace soft.square.net.WebApi.Workflows.Testing;

/// <summary>A record waiting for a decision, and what the checks need around it.</summary>
/// <param name="Record">The record, as <c>module:type:id</c>, bound to <paramref name="RunId"/>.</param>
/// <param name="RunId">The run stored on the record.</param>
/// <param name="Area">The record's area. The identity holds the command permission for the record.</param>
/// <param name="OtherRecord">Another record of the same type and area, bound to <b>another</b> run.</param>
/// <param name="OtherArea">An area that is not the record's.</param>
/// <param name="MayNotDecide">
/// Users the module's own rules keep from deciding about the record (its requester, say). Empty when it has no such rule.
/// </param>
public sealed record WorkflowApproversContractCase(
    string Record, string RunId, string Area, string OtherRecord, string OtherArea, IReadOnlyList<string> MayNotDecide);

/// <summary>What the approvers route answered.</summary>
/// <param name="Approvers">The body of a successful answer, else null.</param>
public sealed record WorkflowApproversReply(int Status, WorkflowApproversResponse? Approvers = null);

/// <summary>
/// The module's side of <see cref="WorkflowApproversContract"/>, for one action. Run it against the module's real route
/// (a test server), so the route's own authorization is part of what is checked.
/// </summary>
public interface IWorkflowApproversHarness
{
    /// <summary>The module's own manifest.</summary>
    ModuleManifest Manifest { get; }

    string ActionKey { get; }

    int ActionVersion { get; }

    /// <summary>The client id the test host names for the module's domain (<c>Workflows:Domains:{domain}:ClientId</c>).</summary>
    string EngineId { get; }

    /// <summary>A new case, with every right it needs granted (also after an earlier case's rights were revoked).</summary>
    Task<WorkflowApproversContractCase> ArrangeAsync(CancellationToken ct);

    /// <summary>
    /// Posts the request to the action's approvers route, signed in as <paramref name="callerId"/> (the token subject),
    /// in the case's tenant. The route's <c>{id}</c> is the id in the request's record. The caller holds in the tenant
    /// only what the test host granted: grant nothing to a subject because it appears here.
    /// </summary>
    Task<WorkflowApproversReply> SendAsync(string callerId, WorkflowApproversRequest request, CancellationToken ct);

    /// <summary>What the record stores that a request could change. Equal texts mean nothing was changed.</summary>
    Task<string> SnapshotAsync(string record, CancellationToken ct);

    /// <summary>Takes the command permission away from <see cref="EngineId"/>.</summary>
    Task RevokeEngineAsync(WorkflowApproversContractCase @case, CancellationToken ct);
}

/// <summary>
/// How a module must say who may decide about a record, whoever wrote it. In a test:
/// <c>await WorkflowApproversContract.VerifyAsync(new LeaveApproversHarness(host));</c> once per action with an
/// approvers path. It covers the checks <see cref="WorkflowApproversGuard"/> makes, and that the answer is a usable rule
/// that keeps out those the module keeps out. It cannot check that the levels are the record's own scopes (use
/// <see cref="WorkflowApproversAccepted.Answer"/>, which does), nor a caller that is impersonating the identity.
/// </summary>
public static class WorkflowApproversContract
{
    private const string NewsroomClient = "elsa-workflows";

    /// <summary>Runs every check and reports all that failed.</summary>
    /// <exception cref="WorkflowContractException">At least one check failed.</exception>
    public static async Task VerifyAsync(IWorkflowApproversHarness harness, CancellationToken ct = default)
    {
        var action = harness.Manifest.Workflows?.Action(harness.ActionKey, harness.ActionVersion)
            ?? throw new ArgumentException($"The manifest declares no action '{harness.ActionKey}' v{harness.ActionVersion}.", nameof(harness));
        if (action.ApproversPath is null)
            throw new ArgumentException($"Action '{harness.ActionKey}' declares no approvers path.", nameof(harness));
        var failures = new List<string>();
        var own = "";

        var first = await harness.ArrangeAsync(ct);
        own = first.Record;
        var request = new WorkflowApproversRequest(first.RunId, first.Record, first.Area);
        var before = await harness.SnapshotAsync(first.Record, ct);
        var reply = await harness.SendAsync(harness.EngineId, request, ct);
        if (!Succeeded(reply))
            failures.Add($"The identity's request about a waiting record was not answered (status {reply.Status}).");
        else
        {
            var answer = reply.Approvers!;
            if (answer.ToRule(action) is not { } rule)
                failures.Add("The answer is not a valid rule: 1 to 16 levels of 'kind:id' scopes, never the tenant scope, " +
                             "and at most 8 excluded users.");
            else
                foreach (var user in first.MayNotDecide.Where(u => !rule.Excluded.Contains(u, StringComparer.OrdinalIgnoreCase)))
                    failures.Add($"The answer does not exclude '{user}', whom the module keeps from deciding.");
            if (answer.Refused) failures.Add("A request that names no user cannot be refused.");

            var again = await harness.SendAsync(harness.EngineId, request, ct);
            if (!Succeeded(again) || !Same(again.Approvers!, answer))
                failures.Add($"The same request asked again must get the same answer (status {again.Status}).");
        }
        if (await harness.SnapshotAsync(first.Record, ct) != before) failures.Add("Asking who may decide changed the record.");

        var callers = new List<string> { WorkflowCommandContract.StrangerId };
        if (harness.EngineId != NewsroomClient) callers.Add(NewsroomClient);
        callers.AddRange(first.MayNotDecide);
        foreach (var caller in callers)
            await Refused(request, $"a request by '{caller}'", [401, 403], caller);

        if (!RunRecordRef.TryParse(first.Record, out var record))
            failures.Add($"The case's record '{first.Record}' is not module:type:id.");
        else
        {
            await Refused(request with { RunId = Guid.NewGuid().ToString("n") }, "another run", [404]);
            await Refused(request with { Area = first.OtherArea }, "another area", [404]);
            await Refused(request with { Record = first.OtherRecord }, "another record", [404], watch: first.OtherRecord);
            await Refused(request with { Record = (record with { Id = Guid.NewGuid().ToString("n") }).ToString() },
                "a record that does not exist", [404]);
            await Refused(request with { Record = (record with { Module = "other-module" }).ToString() },
                "a record of another module", [400, 404]);
            await Refused(request with { Record = (record with { Type = "other-type" }).ToString() },
                "a record of another type", [400, 404]);
        }

        var last = await harness.ArrangeAsync(ct);
        own = last.Record;
        await harness.RevokeEngineAsync(last, ct);
        await Refused(new(last.RunId, last.Record, last.Area), "the identity without its command permission", [403, 404]);

        if (failures.Count > 0) throw new WorkflowContractException(failures, "workflow approvers");

        async Task Refused(WorkflowApproversRequest asked, string what, int[] statuses, string? caller = null, string? watch = null)
        {
            var watched = watch is null ? new[] { own } : [own, watch];
            var held = new List<string>();
            foreach (var item in watched) held.Add(await harness.SnapshotAsync(item, ct));
            var answered = await harness.SendAsync(caller ?? harness.EngineId, asked, ct);
            if (!statuses.Contains(answered.Status))
                failures.Add($"{char.ToUpperInvariant(what[0])}{what[1..]} must be refused with " +
                             $"{string.Join(" or ", statuses)}, not answered {answered.Status}.");
            for (var i = 0; i < watched.Length; i++)
                if (await harness.SnapshotAsync(watched[i], ct) != held[i])
                    failures.Add($"{char.ToUpperInvariant(what[0])}{what[1..]} changed record '{watched[i]}'.");
        }
    }

    private static bool Succeeded(WorkflowApproversReply reply) => reply.Status is >= 200 and < 300 && reply.Approvers is not null;

    private static bool Same(WorkflowApproversResponse a, WorkflowApproversResponse b) =>
        a.Named == b.Named && a.Refused == b.Refused && (a.Excluded ?? []).SequenceEqual(b.Excluded ?? [])
        && a.Levels.Count == b.Levels.Count && a.Levels.Zip(b.Levels).All(pair => pair.First.SequenceEqual(pair.Second));
}
