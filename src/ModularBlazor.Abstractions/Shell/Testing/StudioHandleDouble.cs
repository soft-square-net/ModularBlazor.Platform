namespace soft.square.net.ModularBlazor.Abstractions.Shell.Testing;

/// <summary>
/// A stand-in for a studio session (<see cref="IStudioHandle"/>), for testing panels that act on a studio (Module.Ai,
/// Module.Search) and for checking a studio's implementation against the same expectations. It keeps no design: it
/// records each applied call as one Undo step, checks the parts it is told about, and can be told to refuse.
/// <code>
/// var studio = new StudioHandleDouble("contentdesigner", "content.post", "42") { Parts = { "p1", "p2" } };
/// registry.Register(studio);
/// // ... the panel applies its suggestion ...
/// studio.Applied.Single().Ops.ShouldContain(StudioLayoutOp.Hide("p1"));
/// studio.Undo();
/// studio.Commit(StudioCommitKinds.Saved);   // as if the user saved: IStudioCommits.Committed is raised
/// </code>
/// </summary>
public sealed class StudioHandleDouble(string studio, string contextKey, string contextValue) : IStudioHandle, IStudioCommits
{
    private readonly List<StudioProblem> _problems = [];
    private readonly Stack<AppliedLayout> _undo = new();
    private string _view = StudioViews.Desktop;
    private string _culture = "ar";
    private string? _selection;

    /// <summary>One applied call: the view, the operations and the options it came with.</summary>
    public sealed record AppliedLayout(string View, IReadOnlyList<StudioLayoutOp> Ops, StudioLayoutOptions? Options, long Revision);

    public string Studio { get; } = studio;
    public string ContextKey { get; } = contextKey;
    public string ContextValue { get; } = contextValue;

    public string View
    {
        get => _view;
        set { _view = value; Changed?.Invoke(); }
    }

    public string Culture
    {
        get => _culture;
        set { _culture = value; Changed?.Invoke(); }
    }

    public string? Selection => _selection;

    public long Revision { get; private set; } = 1;

    /// <summary>The part ids the design has; operations on others are refused as <see cref="StudioLayoutRefusals.Invalid"/>. Empty: any id.</summary>
    public HashSet<string> Parts { get; } = new(StringComparer.Ordinal);

    /// <summary>The views it designs; another is refused as <see cref="StudioLayoutRefusals.Unsupported"/>.</summary>
    public HashSet<string> Views { get; } = new(StringComparer.OrdinalIgnoreCase) { StudioViews.Desktop, StudioViews.Tablet, StudioViews.Mobile, StudioViews.Amp };

    /// <summary>False: the user may not arrange the item (every call is refused as <see cref="StudioLayoutRefusals.Forbidden"/>).</summary>
    public bool CanArrange { get; set; } = true;

    /// <summary>Set to refuse the next calls with this code and reason (e.g. <see cref="StudioLayoutRefusals.Busy"/>).</summary>
    public (string Code, string Reason)? RefuseWith { get; set; }

    /// <summary>The calls applied, oldest first (an Undo removes the last).</summary>
    public IReadOnlyList<AppliedLayout> Applied => _undo.Reverse().ToList();

    /// <summary>The Undo steps, as the studio's history would show them (the call's label, or "Layout").</summary>
    public IReadOnlyList<string> UndoLabels => _undo.Select(a => a.Options?.Label ?? "Layout").ToList();

    /// <summary>How many times <see cref="CheckAsync"/> ran.</summary>
    public int Checks { get; private set; }

    /// <summary>What the next <see cref="CheckAsync"/> sets as the problems (null: they stay as they are).</summary>
    public IReadOnlyList<StudioProblem>? NextCheck { get; set; }

    public event Action? Changed;

    /// <inheritdoc />
    public event Action<StudioCommit>? Committed;

    /// <summary>The user id <see cref="Commit"/> puts on its commits.</summary>
    public string? UserId { get; set; } = "user-1";

    /// <summary>The commits raised, oldest first.</summary>
    public List<StudioCommit> Commits { get; } = [];

    /// <summary>Whether anything still listens to <see cref="Committed"/> (a panel that forgot to unsubscribe keeps its module loaded).</summary>
    public bool HasCommitListeners => Committed is not null;

    /// <summary>
    /// Raises <see cref="Committed"/> as the studio would after the server accepted a save, publish or unpublish
    /// (<see cref="StudioCommitKinds"/>), and returns the commit.
    /// </summary>
    public StudioCommit Commit(string kind, string target = StudioCommitTargets.Design, long? version = null, bool republished = false,
        string? partId = null, DateTimeOffset? at = null)
    {
        var commit = StudioCommit.Of(this, kind, target, UserId, version, at ?? DateTimeOffset.UtcNow, republished, partId);
        Commits.Add(commit);
        Committed?.Invoke(commit);
        return commit;
    }

    public IReadOnlyList<StudioProblem> Problems(string? selection = null) =>
        selection is null ? _problems.ToList() : _problems.Where(p => p.PartId == selection).ToList();

    /// <summary>Sets the problems and warnings (as a check or a content refusal would).</summary>
    public void SetProblems(params StudioProblem[] problems)
    {
        _problems.Clear();
        _problems.AddRange(problems);
        Changed?.Invoke();
    }

    public Task<StudioLayoutResult> ApplyLayoutAsync(string view, IReadOnlyList<StudioLayoutOp> ops, StudioLayoutOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StudioLayoutResult Refuse(string code, string reason) => StudioLayoutResult.Refused(code, reason, Revision);

        if (!CanArrange) return Task.FromResult(Refuse(StudioLayoutRefusals.Forbidden, "You may not arrange this item."));
        if (RefuseWith is { } refusal) return Task.FromResult(Refuse(refusal.Code, refusal.Reason));
        if (options?.BaseRevision is { } at && at != Revision)
            return Task.FromResult(Refuse(StudioLayoutRefusals.Stale, "The design changed since the suggestion was made."));
        if (!Views.Contains(view)) return Task.FromResult(Refuse(StudioLayoutRefusals.Unsupported, $"The studio has no view '{view}'."));
        if (ops is not { Count: > 0 }) return Task.FromResult(Refuse(StudioLayoutRefusals.Invalid, "There is nothing to apply."));
        foreach (var op in ops)
        {
            if (!StudioLayoutOps.All.Contains(op.Kind))
                return Task.FromResult(Refuse(StudioLayoutRefusals.Unsupported, $"The studio does not know the operation '{op.Kind}'."));
            if (op.Kind != StudioLayoutOps.Insert && string.IsNullOrEmpty(op.Target))
                return Task.FromResult(Refuse(StudioLayoutRefusals.Invalid, $"'{op.Kind}' needs a part."));
            if (Parts.Count > 0 && op.Target is { } target && !Parts.Contains(target))
                return Task.FromResult(Refuse(StudioLayoutRefusals.Invalid, $"The design has no part '{target}'."));
            if (op.Kind is StudioLayoutOps.Move or StudioLayoutOps.Insert && (string.IsNullOrEmpty(op.Parent) || Parts.Count > 0 && !Parts.Contains(op.Parent)))
                return Task.FromResult(Refuse(StudioLayoutRefusals.Invalid, $"'{op.Kind}' needs a container the design has."));
        }

        Revision++;
        _undo.Push(new AppliedLayout(view, ops.ToList(), options, Revision));
        Changed?.Invoke();
        return Task.FromResult(StudioLayoutResult.Done(Revision));
    }

    /// <summary>Undoes the last applied call (as the user pressing Undo); false when there is none.</summary>
    public bool Undo()
    {
        if (!_undo.TryPop(out _)) return false;
        Touch();
        return true;
    }

    public bool Select(string? partId)
    {
        if (partId is not null && Parts.Count > 0 && !Parts.Contains(partId)) return false;
        _selection = partId;
        Changed?.Invoke();
        return true;
    }

    public Task CheckAsync(CancellationToken cancellationToken = default)
    {
        Checks++;
        if (NextCheck is { } next) SetProblems([.. next]);
        return Task.CompletedTask;
    }

    private void Touch()
    {
        Revision++;
        Changed?.Invoke();
    }
}
