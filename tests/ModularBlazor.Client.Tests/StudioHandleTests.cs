using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.ModularBlazor.Abstractions.Shell.Testing;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// The studio contract (C1): the host's registry finds the open session of a studio for an item, and the test double
/// behaves as a studio must (one Undo step per call, all or nothing, refusals with a reason, problems kept apart).
/// </summary>
public sealed class StudioHandleTests
{
    [Fact]
    public void The_registry_finds_a_session_by_studio_and_item_and_forgets_it_when_disposed()
    {
        var registry = new StudioHandleRegistry();
        var changes = 0;
        registry.Changed += () => changes++;
        var post42 = new StudioHandleDouble("contentdesigner", "content.post", "42");
        var post43 = new StudioHandleDouble("contentdesigner", "content.post", "43");

        var registration = registry.Register(post42);
        registry.Register(post43);

        registry.Find("ContentDesigner", "42").ShouldBeSameAs(post42);
        registry.Find("contentdesigner", "44").ShouldBeNull();
        registry.Find("elsa", "42").ShouldBeNull();
        registry.Open("contentdesigner").ShouldBe([post42, post43]);

        registration.Dispose();
        registration.Dispose(); // once
        registry.Find("contentdesigner", "42").ShouldBeNull();
        changes.ShouldBe(3);
    }

    [Fact]
    public void Registering_the_same_item_again_replaces_the_old_session()
    {
        var registry = new StudioHandleRegistry();
        var first = new StudioHandleDouble("contentdesigner", "content.post", "42");
        var second = new StudioHandleDouble("contentdesigner", "content.post", "42");
        var old = registry.Register(first);
        registry.Register(second);

        registry.Open("contentdesigner").ShouldBe([second]);
        old.Dispose(); // the replaced registration does not remove the new one
        registry.Find("contentdesigner", "42").ShouldBeSameAs(second);
    }

    [Fact]
    public void Problem_sources_are_kept_per_item_and_a_failing_one_does_not_empty_the_list()
    {
        var sources = new StudioProblemSourceRegistry();
        var changes = 0;
        sources.Changed += () => changes++;
        var ads = new FakeSource(new StudioProblem("ad-unknown-slot", "x", StudioProblemSeverity.Warning, "block:ad-slot-1", Source: "ads"));
        var broken = new FakeSource { Throws = true };

        var registration = sources.Register("contentdesigner", "42", ads);
        sources.Register("contentdesigner", "42", broken);
        sources.Register("contentdesigner", "43", new FakeSource(new StudioProblem("other", "y", StudioProblemSeverity.Problem)));

        sources.For("ContentDesigner", "42").Select(p => p.Code).ShouldBe(["ad-unknown-slot"]);
        sources.For("contentdesigner", "44").ShouldBeEmpty();

        ads.Set(new StudioProblem("ad-over-limit", "z", StudioProblemSeverity.Warning, Source: "ads"));
        sources.For("contentdesigner", "42").Select(p => p.Code).ShouldBe(["ad-over-limit"]);

        var before = changes;
        registration.Dispose();
        registration.Dispose(); // once
        sources.For("contentdesigner", "42").ShouldBeEmpty();
        changes.ShouldBe(before + 1);
        ads.Set(); // a disposed source no longer reaches the registry
        changes.ShouldBe(before + 1);
    }

    [Fact]
    public async Task A_set_data_op_is_a_layout_operation_the_contract_names()
    {
        StudioLayoutOps.All.ShouldContain(StudioLayoutOps.SetData);
        var data = System.Text.Json.JsonSerializer.SerializeToElement(new { slot = "top-banner" });
        var op = StudioLayoutOp.SetData("block:ad-slot-1", data);
        op.Kind.ShouldBe(StudioLayoutOps.SetData);
        op.Target.ShouldBe("block:ad-slot-1");
        op.Value!.Value.GetProperty("slot").GetString().ShouldBe("top-banner");

        var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "block:ad-slot-1" } };
        (await studio.ApplyLayoutAsync(StudioViews.Mobile, [op])).Applied.ShouldBeTrue();
    }

    private sealed class FakeSource(params StudioProblem[] problems) : IStudioProblemSource
    {
        private IReadOnlyList<StudioProblem> _problems = problems;
        public bool Throws { get; init; }
        public IReadOnlyList<StudioProblem> Problems() => Throws ? throw new InvalidOperationException("broken") : _problems;
        public event Action? Changed;
        public void Set(params StudioProblem[] next) { _problems = next; Changed?.Invoke(); }
    }

    [Fact]
    public async Task An_apply_is_one_undo_step_with_its_label()
    {
        var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "root", "p1", "p2" } };
        var before = studio.Revision;

        var result = await studio.ApplyLayoutAsync(StudioViews.Mobile,
            [StudioLayoutOp.Hide("p1"), StudioLayoutOp.Move("p2", "root", 0), StudioLayoutOp.Token("p2", "color", "accent")],
            new StudioLayoutOptions { Label = "Apply AI layout", Source = "Module.Ai", BaseRevision = before });

        result.Applied.ShouldBeTrue();
        result.Revision.ShouldBe(before + 1);
        studio.Applied.ShouldHaveSingleItem().Ops.Count.ShouldBe(3);
        studio.UndoLabels.ShouldBe(["Apply AI layout"]);
        studio.Undo().ShouldBeTrue();
        studio.Applied.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("forbidden")]
    [InlineData("stale")]
    [InlineData("invalid-part")]
    [InlineData("unsupported-op")]
    [InlineData("unsupported-view")]
    [InlineData("busy")]
    public async Task A_refused_apply_changes_nothing_and_says_why(string why)
    {
        var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "root", "p1" } };
        var ops = new List<StudioLayoutOp> { StudioLayoutOp.Hide("p1") };
        StudioLayoutOptions? options = null;
        var view = StudioViews.Desktop;
        var expected = why;
        switch (why)
        {
            case "forbidden": studio.CanArrange = false; break;
            case "stale": options = new() { BaseRevision = studio.Revision - 1 }; break;
            case "invalid-part": ops.Add(StudioLayoutOp.Remove("nope")); expected = StudioLayoutRefusals.Invalid; break;
            case "unsupported-op": ops.Add(new StudioLayoutOp("rotate", "p1")); expected = StudioLayoutRefusals.Unsupported; break;
            case "unsupported-view": view = "print"; expected = StudioLayoutRefusals.Unsupported; break;
            case "busy": studio.RefuseWith = (StudioLayoutRefusals.Busy, "Saving; try again."); break;
        }
        var revision = studio.Revision;

        var result = await studio.ApplyLayoutAsync(view, ops, options);

        result.Applied.ShouldBeFalse();
        result.Code.ShouldBe(expected);
        result.Reason.ShouldNotBeNullOrWhiteSpace();
        studio.Revision.ShouldBe(revision);
        studio.Applied.ShouldBeEmpty();
    }

    [Fact]
    public async Task Problems_and_warnings_are_kept_apart_and_read_by_selection()
    {
        var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "p1", "p2" } };
        studio.NextCheck =
        [
            new StudioProblem("required", "The headline is required.", StudioProblemSeverity.Problem, "p1", "/headline"),
            new StudioProblem("contrast", "Low contrast.", StudioProblemSeverity.Warning, "p2"),
            new StudioProblem("content.refused", "Content refused the save.", StudioProblemSeverity.Problem, Source: "content"),
        ];

        await studio.CheckAsync();

        studio.Checks.ShouldBe(1);
        studio.Problems().Count(p => p.Severity == StudioProblemSeverity.Problem).ShouldBe(2);
        studio.Problems().Count(p => p.Severity == StudioProblemSeverity.Warning).ShouldBe(1);
        studio.Problems("p2").ShouldHaveSingleItem().Code.ShouldBe("contrast");
    }

    [Fact]
    public void Selecting_a_part_raises_changed_and_an_unknown_part_is_refused()
    {
        var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "p1" } };
        var changes = 0;
        studio.Changed += () => changes++;

        studio.Select("p1").ShouldBeTrue();
        studio.Selection.ShouldBe("p1");
        studio.Select("nope").ShouldBeFalse();
        studio.Selection.ShouldBe("p1");
        studio.Select(null).ShouldBeTrue();
        studio.View = StudioViews.Amp;
        changes.ShouldBe(3);
    }

    [Fact]
    public void A_commit_carries_the_item_view_culture_revision_and_user()
    {
        var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Culture = "en", View = StudioViews.Mobile, UserId = "u-7" };
        IStudioHandle handle = studio;
        var seen = new List<StudioCommit>();
        ((IStudioCommits)handle).Committed += seen.Add;
        var at = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

        studio.Commit(StudioCommitKinds.Published, version: 5, republished: true, at: at);

        var commit = seen.ShouldHaveSingleItem();
        commit.ShouldBe(new StudioCommit(StudioCommitKinds.Published, StudioCommitTargets.Design, "contentdesigner", "content.post", "42",
            "u-7", 5, studio.Revision, StudioViews.Mobile, "en", at, Republished: true));
        studio.Commits.ShouldBe(seen);
    }

    [Fact]
    public void A_subscriber_that_unsubscribes_leaves_no_handler_behind()
    {
        var studio = new StudioHandleDouble("contentdesigner", "content.post", "42");
        var count = 0;
        void OnCommitted(StudioCommit _) => count++;

        studio.Committed += OnCommitted;
        studio.Commit(StudioCommitKinds.Saved, StudioCommitTargets.Values, partId: "content:c1");
        studio.Committed -= OnCommitted;
        studio.Commit(StudioCommitKinds.Unpublished);

        count.ShouldBe(1);
        studio.HasCommitListeners.ShouldBeFalse();
        studio.Commits.Select(c => c.Kind).ShouldBe([StudioCommitKinds.Saved, StudioCommitKinds.Unpublished]);
    }

    [Fact]
    public void The_kinds_and_targets_are_closed_lists()
    {
        StudioCommitKinds.All.ShouldBe(["saved", "published", "unpublished"]);
        StudioCommitTargets.All.ShouldBe(["design", "values", "display"]);
    }
}
