using System.Text.Json;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Decisions;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Workflows;

namespace soft.square.net.WebApi.Workflows.Testing;

/// <summary>A fresh happening of the event under test, and what the checks need around it.</summary>
/// <param name="Notice">
/// The notice the module raised for it: its record, area and occurrence are the module's, and the identity holds the
/// command permission. For a start, no run is stored for the occurrence yet. For a signal, <paramref name="RunId"/> is
/// the run stored on the record.
/// </param>
/// <param name="RunId">For a signal, the run stored on the record. Null for a start.</param>
/// <param name="OtherRecord">
/// Another record of the same type and area that this occurrence is not about. For a signal, it is bound to
/// <b>another</b> run.
/// </param>
/// <param name="OtherArea">An area that is not the record's.</param>
public sealed record WorkflowEventContractCase(WorkflowSignal Notice, string? RunId, string OtherRecord, string OtherArea);

/// <summary>What the confirm route answered.</summary>
/// <param name="Confirmation">The body of a successful answer, else null.</param>
public sealed record WorkflowEventReply(int Status, WorkflowEventConfirmation? Confirmation = null);

/// <summary>
/// The module's side of <see cref="WorkflowEventContract"/>, for one event. Run it against the module's real route (a
/// test server), so the route's own authorization and the module's save are part of what is checked.
/// </summary>
public interface IWorkflowEventHarness
{
    /// <summary>The module's own manifest.</summary>
    ModuleManifest Manifest { get; }

    string EventKey { get; }

    int EventVersion { get; }

    /// <summary>The client id the test host names for the module's domain (<c>Workflows:Domains:{domain}:ClientId</c>).</summary>
    string EngineId { get; }

    /// <summary>A new case, with every right it needs granted (also after an earlier case's rights were revoked).</summary>
    Task<WorkflowEventContractCase> ArrangeAsync(CancellationToken ct);

    /// <summary>
    /// Posts the request to the event's confirm route, signed in as <paramref name="callerId"/> (the token subject), in
    /// the case's tenant. The route's <c>{id}</c> is the id in the request's record. The caller holds in the tenant only
    /// what the test host granted: grant nothing to a subject because it appears here.
    /// </summary>
    Task<WorkflowEventReply> SendAsync(string callerId, WorkflowEventConfirmRequest request, CancellationToken ct);

    /// <summary>
    /// What the record stores for workflows: its stored run at least, and anything else a confirmation could change.
    /// Equal texts mean nothing was changed.
    /// </summary>
    Task<string> SnapshotAsync(string record, CancellationToken ct);

    /// <summary>Takes the command permission away from <see cref="EngineId"/>.</summary>
    Task RevokeEngineAsync(WorkflowEventContractCase @case, CancellationToken ct);
}

/// <summary>
/// How a module must confirm a workflow event, whoever wrote it. In a test:
/// <c>await WorkflowEventContract.VerifyAsync(new LeaveSubmittedHarness(host));</c> once per declared event. It covers
/// the checks <see cref="WorkflowEventGuard"/> makes, and the module's own part: confirming only what it raised, and for
/// a start storing one run per occurrence. It cannot check a caller that is impersonating the identity, nor that the
/// module publishes the notice with the change that caused it.
/// </summary>
public static class WorkflowEventContract
{
    private const string NewsroomClient = "elsa-workflows";
    private const int Parallel = 6;

    /// <summary>Runs every check and reports all that failed.</summary>
    /// <exception cref="WorkflowContractException">At least one check failed.</exception>
    public static async Task VerifyAsync(IWorkflowEventHarness harness, CancellationToken ct = default)
    {
        var declared = harness.Manifest.Workflows?.Event(harness.EventKey, harness.EventVersion)
            ?? throw new ArgumentException($"The manifest declares no event '{harness.EventKey}' v{harness.EventVersion}.", nameof(harness));
        var run = new Run(harness, declared, ct);

        await run.ConfirmedAndAskedAgain();
        await run.OtherCallers();
        await run.WhatTheModuleDidNotRaise();
        await run.IdentityWithoutTheRight();
        if (declared.Kind == WorkflowEventKinds.Start) await run.AskedSeveralTimesAtOnce();

        if (run.Failures.Count > 0) throw new WorkflowContractException(run.Failures, "workflow event");
    }

    private sealed class Run(IWorkflowEventHarness harness, WorkflowEventDefinition declared, CancellationToken ct)
    {
        public List<string> Failures { get; } = [];

        /// <summary>The current case's record: no refused request may change it.</summary>
        private string _own = "";

        private bool Starts => declared.Kind == WorkflowEventKinds.Start;

        public async Task ConfirmedAndAskedAgain()
        {
            var (@case, request) = await Arrange();
            if (request is null) return;
            var record = request.Record;
            var before = await harness.SnapshotAsync(record, ct);

            var first = await harness.SendAsync(harness.EngineId, request, ct);
            if (!Succeeded(first)) { Fail($"A notice the module raised was not confirmed (status {first.Status})."); return; }
            var answer = first.Confirmation!;
            Matches(answer, request);
            var after = await harness.SnapshotAsync(record, ct);
            if (Starts && after == before)
                Fail("A confirmed start left the snapshot unchanged: the run must be stored, and the snapshot must show it.");
            if (!Starts && after != before) Fail("Confirming a signal changed the record.");

            var again = await harness.SendAsync(harness.EngineId, request, ct);
            Same(again, answer, "The same request asked again");
            if (Starts)
                Same(await harness.SendAsync(harness.EngineId, request with { RunId = NewId() }, ct), answer,
                    "The occurrence asked again with another run id (the first run id must come back)");
            if (await harness.SnapshotAsync(record, ct) != after) Fail("Asking again changed the record.");

            if (@case.OtherRecord == record) Fail("The case's other record is the notice's own record.");
        }

        public async Task OtherCallers()
        {
            var (_, request) = await Arrange();
            if (request is null) return;
            var callers = new List<string> { WorkflowCommandContract.StrangerId };
            if (harness.EngineId != NewsroomClient) callers.Add(NewsroomClient);
            foreach (var caller in callers)
                await Refused(request, $"a confirmation asked by '{caller}'", [401, 403], caller);

            // A refusal must not have bound anything: the identity's own request gets its own run id.
            var mine = Starts ? request with { RunId = NewId() } : request;
            var reply = await harness.SendAsync(harness.EngineId, mine, ct);
            if (!Succeeded(reply) || reply.Confirmation!.RunId != mine.RunId)
                Fail($"After refused calls the identity's own request must be confirmed with its run id (status {reply.Status}).");
            else
            {
                var stranger = await harness.SendAsync(WorkflowCommandContract.StrangerId, mine, ct);
                if (stranger.Status is not (401 or 403)) Fail($"Another caller got {stranger.Status} for a confirmed occurrence.");
            }
        }

        public async Task WhatTheModuleDidNotRaise()
        {
            var (@case, request) = await Arrange();
            if (request is null) return;
            if (!RunRecordRef.TryParse(request.Record, out var record))
            {
                Fail($"The case's record '{request.Record}' is not module:type:id.");
                return;
            }
            await Refused(request with { Occurrence = NewId() }, "an occurrence the module did not raise", [404]);
            await Refused(request with { Area = @case.OtherArea }, "another area", [404]);
            await Refused(request with { Record = @case.OtherRecord }, "another record", [404], watch: @case.OtherRecord);
            await Refused(request with { Record = (record with { Id = NewId() }).ToString() }, "a record that does not exist", [404]);
            await Refused(request with { Record = (record with { Module = "other-module" }).ToString() },
                "a record of another module", [400, 404]);
            await Refused(request with { Record = (record with { Type = "other-type" }).ToString() },
                "a record of another type", [400, 404]);
            if (!Starts) await Refused(request with { RunId = NewId() }, "a signal for another run", [404]);
        }

        public async Task IdentityWithoutTheRight()
        {
            var (@case, request) = await Arrange();
            if (request is null) return;
            await harness.RevokeEngineAsync(@case, ct);
            await Refused(request, "the identity without its command permission", [403, 404]);
        }

        public async Task AskedSeveralTimesAtOnce()
        {
            var (_, request) = await Arrange();
            if (request is null) return;
            var offers = Enumerable.Range(0, Parallel).Select(_ => request with { RunId = NewId() }).ToList();
            var replies = await Task.WhenAll(offers.Select(offer => Task.Run(() => harness.SendAsync(harness.EngineId, offer, ct), ct)));
            foreach (var reply in replies.Where(r => !Succeeded(r) && r.Status != 409))
                Fail($"A start confirmed several times at once got {reply.Status}; a copy that loses gets 409 or the answer.");
            var settled = await harness.SendAsync(harness.EngineId, request with { RunId = NewId() }, ct);
            if (!Succeeded(settled)) { Fail($"After requests at once, the start must be confirmed (status {settled.Status})."); return; }
            var winner = settled.Confirmation!.RunId;
            if (offers.All(o => o.RunId != winner))
                Fail("Requests sent at once stored none of the offered run ids.");
            var told = replies.Where(Succeeded).Select(r => r.Confirmation!.RunId).Distinct().ToList();
            if (told.Any(id => id != winner))
                Fail($"A start asked {Parallel} times at once was given {told.Count} run ids, not the one stored.");
        }

        private void Matches(WorkflowEventConfirmation answer, WorkflowEventConfirmRequest request)
        {
            if (answer.RunId != request.RunId)
                Fail(Starts ? "The first confirmation of a start must store and answer the offered run id."
                    : "A signal's confirmation must answer the run asked about.");
            if (answer.Record != request.Record || answer.Area != request.Area)
                Fail("The confirmation's record and area must be the module's own, as asked.");
            if (Starts && !RunRecordRef.IsSafeId(answer.Definition))
                Fail("A start's confirmation names the workflow definition (1 to 128 letters, digits, '-', '_', '.' or ':').");
            if (!Starts && answer.Definition is not null) Fail("A signal's confirmation names no definition.");

            var payload = answer.Payload is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } given
                ? given : (JsonElement?)null;
            if (declared.PayloadSchema is null)
            {
                if (payload is { } extra && !(extra.ValueKind == JsonValueKind.Object && !extra.EnumerateObject().Any()))
                    Fail("The event declares no payload schema, but the confirmation carries a payload.");
            }
            else if (!DecisionSchema.TryRead(declared.PayloadSchema, out var fields, out _) || DecisionSchema.Validate(fields, payload).Count > 0)
                Fail("The confirmation's payload does not fit the event's payload schema.");
        }

        private void Same(WorkflowEventReply reply, WorkflowEventConfirmation expected, string what)
        {
            if (!Succeeded(reply) || reply.Confirmation!.RunId != expected.RunId || reply.Confirmation.Record != expected.Record
                || reply.Confirmation.Area != expected.Area || reply.Confirmation.Definition != expected.Definition)
                Fail($"{what} must get the same answer (status {reply.Status}).");
        }

        private async Task<(WorkflowEventContractCase Case, WorkflowEventConfirmRequest? Request)> Arrange()
        {
            var @case = await harness.ArrangeAsync(ct);
            var notice = @case.Notice;
            _own = notice.Record;
            if (notice.Event != declared.Key || notice.Version != declared.Version || (!Starts && @case.RunId is null))
            {
                Fail("The case's notice must be of the event under test, and a signal's case must name the record's run.");
                return (@case, null);
            }
            return (@case, new(notice.Occurrence, Starts ? NewId() : @case.RunId!, notice.Record, notice.Area));
        }

        private async Task Refused(WorkflowEventConfirmRequest request, string what, int[] statuses,
            string? caller = null, string? watch = null)
        {
            var records = watch is null ? new[] { _own } : [_own, watch];
            var before = new List<string>();
            foreach (var record in records) before.Add(await harness.SnapshotAsync(record, ct));
            var reply = await harness.SendAsync(caller ?? harness.EngineId, request, ct);
            if (!statuses.Contains(reply.Status))
                Fail($"{Capital(what)} must be refused with {string.Join(" or ", statuses)}, not answered {reply.Status}.");
            for (var i = 0; i < records.Length; i++)
                if (await harness.SnapshotAsync(records[i], ct) != before[i])
                    Fail($"{Capital(what)} changed record '{records[i]}'.");
        }

        private static bool Succeeded(WorkflowEventReply reply) => reply.Status is >= 200 and < 300 && reply.Confirmation is not null;

        private static string NewId() => Guid.NewGuid().ToString("n");

        private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

        private void Fail(string failure) => Failures.Add(failure);
    }
}
