using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Workflows;

namespace soft.square.net.WebApi.Workflows.Testing;

/// <summary>A fresh record, ready for the action under test, and what the checks need around it.</summary>
/// <param name="Command">
/// A command the module must carry out: the record is bound to its run, its area and expected version are the record's,
/// the identity holds the command permission, and when the action requires a decision it names a person who holds the
/// decision permission on the record now. When the action takes an optional decision, name one too.
/// </param>
/// <param name="OtherRecord">Another record of the same type and area, bound to <b>another</b> run.</param>
/// <param name="OtherArea">An area that is not the record's.</param>
/// <param name="Outsider">A person of the tenant who does not hold the decision permission on the record.</param>
public sealed record WorkflowContractCase(
    WorkflowCommandEnvelope Command, string OtherRecord, string OtherArea, string Outsider);

/// <summary>What the action's route answered.</summary>
/// <param name="Response">The body of a successful answer, else null.</param>
public sealed record WorkflowContractReply(int Status, WorkflowCommandResponse? Response = null);

/// <summary>
/// The module's side of <see cref="WorkflowCommandContract"/>, for one action. Run it against the module's real route
/// (a test server), so the route's own authorization and the module's save are part of what is checked.
/// </summary>
public interface IWorkflowCommandHarness
{
    /// <summary>The module's own manifest.</summary>
    ModuleManifest Manifest { get; }

    string ActionKey { get; }

    int ActionVersion { get; }

    /// <summary>The client id the test host names for the module's domain (<c>Workflows:Domains:{domain}:ClientId</c>).</summary>
    string EngineId { get; }

    /// <summary>A new case, with every right it needs granted (also after an earlier case's rights were revoked).</summary>
    Task<WorkflowContractCase> ArrangeAsync(CancellationToken ct);

    /// <summary>
    /// Posts the command to the action's route, signed in as <paramref name="callerId"/> (the token subject), in the
    /// case's tenant. The route's <c>{id}</c> is the id in the command's record. The caller holds in the tenant only what
    /// the test host granted: grant nothing to a subject because it appears here.
    /// </summary>
    Task<WorkflowContractReply> SendAsync(string callerId, WorkflowCommandEnvelope command, CancellationToken ct);

    /// <summary>
    /// Anything that differs after a command changed the record (its version and history, say). Equal texts mean nothing
    /// was changed.
    /// </summary>
    Task<string> SnapshotAsync(string record, CancellationToken ct);

    /// <summary>Takes the decision permission away from the case's decision person.</summary>
    Task RevokeDeciderAsync(WorkflowContractCase @case, CancellationToken ct);

    /// <summary>Takes the command permission away from <see cref="EngineId"/>.</summary>
    Task RevokeEngineAsync(WorkflowContractCase @case, CancellationToken ct);
}

/// <summary>One or more checks of the contract failed.</summary>
public sealed class WorkflowContractException(IReadOnlyList<string> failures, string contract = "workflow command")
    : Exception($"The {contract} contract is not met:{Environment.NewLine}- {string.Join($"{Environment.NewLine}- ", failures)}")
{
    public IReadOnlyList<string> Failures { get; } = failures;
}

/// <summary>
/// What a module's workflow action must do, whoever wrote it. In a test:
/// <c>await WorkflowCommandContract.VerifyAsync(new LeaveApproveHarness(host));</c> once per action. It covers the checks
/// <see cref="WorkflowCommandGuard"/> makes, and the module's own part: the expected version, and saving the change and
/// the command together. It cannot check a caller that is impersonating the identity (the host's own tests do), nor the
/// module's other data rules.
/// </summary>
public static class WorkflowCommandContract
{
    /// <summary>A caller that is no domain's identity.</summary>
    public const string StrangerId = "workflow-contract-stranger";

    private const string NewsroomClient = "elsa-workflows";
    private const int Parallel = 6;

    /// <summary>Runs every check and reports all that failed.</summary>
    /// <exception cref="WorkflowContractException">At least one check failed.</exception>
    public static async Task VerifyAsync(IWorkflowCommandHarness harness, CancellationToken ct = default)
    {
        var action = harness.Manifest.Workflows?.Action(harness.ActionKey, harness.ActionVersion)
            ?? throw new ArgumentException($"The manifest declares no action '{harness.ActionKey}' v{harness.ActionVersion}.", nameof(harness));
        var run = new Run(harness, action, ct);

        await run.CarriedOutOnceAndReplayed();
        await run.CommandIdOfAnotherCommand();
        await run.OtherCallers();
        await run.OtherRunRecordAndArea();
        await run.Decisions();
        await run.StaleVersion();
        await run.IdentityWithoutTheRight();
        await run.SentSeveralTimesAtOnce();

        if (run.Failures.Count > 0) throw new WorkflowContractException(run.Failures);
    }

    private sealed class Run(IWorkflowCommandHarness harness, WorkflowActionDefinition action, CancellationToken ct)
    {
        public List<string> Failures { get; } = [];

        private bool TakesDecision => action.DecisionPermission is not null;

        public async Task CarriedOutOnceAndReplayed()
        {
            var @case = await harness.ArrangeAsync(ct);
            var command = @case.Command;
            var before = await harness.SnapshotAsync(command.Record, ct);

            var first = await harness.SendAsync(harness.EngineId, command, ct);
            if (!Succeeded(first)) { Fail($"A valid command was not carried out (status {first.Status})."); return; }
            if (first.Response!.Replayed) Fail("The first answer says it was replayed.");
            if (action.Outcomes.All(o => o.Key != first.Response.Outcome))
                Fail($"The outcome '{first.Response.Outcome}' is not one the action declares.");
            var after = await harness.SnapshotAsync(command.Record, ct);
            if (after == before) Fail("A command that was carried out left the snapshot unchanged: the checks below prove nothing.");

            var again = await harness.SendAsync(harness.EngineId, command, ct);
            if (!Succeeded(again) || !again.Response!.Replayed || again.Response.Outcome != first.Response.Outcome
                || again.Response.Version != first.Response.Version)
                Fail($"The same command sent again must get the same answer, marked replayed (status {again.Status}).");
            if (await harness.SnapshotAsync(command.Record, ct) != after) Fail("The same command sent again changed the record.");
        }

        public async Task CommandIdOfAnotherCommand()
        {
            var @case = await harness.ArrangeAsync(ct);
            var first = await harness.SendAsync(harness.EngineId, @case.Command, ct);
            if (!Succeeded(first)) return; // reported above
            var after = await harness.SnapshotAsync(@case.Command.Record, ct);
            var other = @case.Command with { ExpectedVersion = first.Response!.Version };
            if (other.ExpectedVersion == @case.Command.ExpectedVersion) other = other with { ExpectedVersion = other.ExpectedVersion + 1 };
            var reply = await harness.SendAsync(harness.EngineId, other, ct);
            if (reply.Status != 409) Fail($"A command id used again for another command must get 409, not {reply.Status}.");
            if (await harness.SnapshotAsync(@case.Command.Record, ct) != after) Fail("A reused command id changed the record.");
        }

        public async Task OtherCallers()
        {
            var @case = await harness.ArrangeAsync(ct);
            var callers = new List<string> { StrangerId, @case.Outsider };
            if (harness.EngineId != NewsroomClient) callers.Add(NewsroomClient);
            if (@case.Command.Decision?.UserId is { } decider) callers.Add(decider);
            foreach (var caller in callers)
                await Refused(@case, @case.Command, $"a command sent by '{caller}'", [401, 403], caller);

            // A refusal must not use up the command id, and the identity must not get a replay's answer by being someone else.
            var reply = await harness.SendAsync(harness.EngineId, @case.Command, ct);
            if (!Succeeded(reply) || reply.Response!.Replayed)
                Fail($"After refused calls the identity's own command must still be carried out (status {reply.Status}).");
            else
            {
                var stranger = await harness.SendAsync(StrangerId, @case.Command, ct);
                if (stranger.Status is not (401 or 403)) Fail($"Another caller got {stranger.Status} for a command already carried out.");
            }
        }

        public async Task OtherRunRecordAndArea()
        {
            var @case = await harness.ArrangeAsync(ct);
            var command = @case.Command;
            if (!RunRecordRef.TryParse(command.Record, out var record))
            {
                Fail($"The case's record '{command.Record}' is not module:type:id.");
                return;
            }
            await Refused(@case, command with { CommandId = NewId(), RunId = NewId() }, "another run", [403, 404]);
            await Refused(@case, command with { CommandId = NewId(), Area = @case.OtherArea }, "another area", [403, 404]);
            await Refused(@case, command with { CommandId = NewId(), Record = @case.OtherRecord }, "another run's record",
                [403, 404], watch: @case.OtherRecord);
            await Refused(@case, command with { CommandId = NewId(), Record = (record with { Id = NewId() }).ToString() },
                "a record that does not exist", [403, 404]);
            await Refused(@case, command with { CommandId = NewId(), Record = (record with { Module = "other-module" }).ToString() },
                "a record of another module", [400, 403, 404]);
            await Refused(@case, command with { CommandId = NewId(), Record = (record with { Type = "other-type" }).ToString() },
                "a record of another type", [400, 403, 404]);
        }

        public async Task Decisions()
        {
            var @case = await harness.ArrangeAsync(ct);
            var command = @case.Command;
            if (!TakesDecision)
            {
                await Refused(@case, command with { CommandId = NewId(), Decision = new(@case.Outsider, NewId()) },
                    "a decision on an action that takes none", [400, 403]);
                return;
            }
            if (command.Decision is not { } decision)
            {
                Fail("The action takes a decision: the case's command must name one.");
                return;
            }
            await Refused(@case, command with { CommandId = NewId(), Decision = decision with { UserId = @case.Outsider } },
                "a decision by a person without the permission", [403]);
            await Refused(@case, command with { CommandId = NewId(), Decision = decision with { UserId = harness.EngineId } },
                "a decision by the workflow identity itself", [400, 403]);
            if (action.DecisionRequired)
                await Refused(@case, command with { CommandId = NewId(), Decision = null }, "a command without its required decision", [400, 403]);
            await harness.RevokeDeciderAsync(@case, ct);
            await Refused(@case, command with { CommandId = NewId() }, "a decision by a person whose permission was revoked", [403]);
        }

        public async Task StaleVersion()
        {
            var @case = await harness.ArrangeAsync(ct);
            await Refused(@case, @case.Command with { CommandId = NewId(), ExpectedVersion = @case.Command.ExpectedVersion + 1 },
                "another expected version", [409, 412]);
        }

        public async Task IdentityWithoutTheRight()
        {
            var @case = await harness.ArrangeAsync(ct);
            await harness.RevokeEngineAsync(@case, ct);
            await Refused(@case, @case.Command, "the identity without its command permission", [403]);
        }

        public async Task SentSeveralTimesAtOnce()
        {
            var @case = await harness.ArrangeAsync(ct);
            var replies = await Task.WhenAll(Enumerable.Range(0, Parallel)
                .Select(_ => Task.Run(() => harness.SendAsync(harness.EngineId, @case.Command, ct), ct)));
            var carriedOut = replies.Count(r => Succeeded(r) && !r.Response!.Replayed);
            if (carriedOut != 1) Fail($"A command sent {Parallel} times at once was carried out {carriedOut} times, not once.");
            foreach (var reply in replies.Where(r => !Succeeded(r) && r.Status != 409))
                Fail($"A command sent several times at once got {reply.Status}; a copy that loses gets 409 or the answer.");
            var again = await harness.SendAsync(harness.EngineId, @case.Command, ct);
            if (!Succeeded(again) || !again.Response!.Replayed) Fail("After copies sent at once, the command must replay.");
        }

        private async Task Refused(WorkflowContractCase @case, WorkflowCommandEnvelope command, string what, int[] statuses,
            string? caller = null, string? watch = null)
        {
            var records = watch is null ? new[] { @case.Command.Record } : [@case.Command.Record, watch];
            var before = new List<string>();
            foreach (var record in records) before.Add(await harness.SnapshotAsync(record, ct));
            var reply = await harness.SendAsync(caller ?? harness.EngineId, command, ct);
            if (!statuses.Contains(reply.Status))
                Fail($"{Capital(what)} must be refused with {string.Join(" or ", statuses)}, not answered {reply.Status}.");
            for (var i = 0; i < records.Length; i++)
                if (await harness.SnapshotAsync(records[i], ct) != before[i])
                    Fail($"{Capital(what)} changed record '{records[i]}'.");
        }

        private static bool Succeeded(WorkflowContractReply reply) => reply.Status is >= 200 and < 300 && reply.Response is not null;

        private static string NewId() => Guid.NewGuid().ToString("n");

        private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

        private void Fail(string failure) => Failures.Add(failure);
    }
}
