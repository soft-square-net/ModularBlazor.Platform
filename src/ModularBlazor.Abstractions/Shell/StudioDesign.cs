using System.Text.Json;

namespace soft.square.net.ModularBlazor.Abstractions.Shell;

/// <summary>
/// What a module's panel needs to read from an open studio that <see cref="IStudioHandle"/> does not give: the blocks of one
/// template in the view being designed, the mode of that view, the regions to place into and the rights the user holds. A
/// studio's handle implements it next to <see cref="IStudioHandle"/>; a panel asks
/// <c>IStudioHandles.Find(...) as IStudioDesignView</c> and shows "the design is not open yet" when that is null. Writing goes
/// through <see cref="IStudioHandle.ApplyLayoutAsync"/>. It names nothing about any one kind of block: the template id is the
/// caller's.
/// </summary>
public interface IStudioDesignView
{
    /// <summary>The view being designed (<see cref="StudioViews"/>).</summary>
    string View { get; }

    /// <summary>
    /// True when the view follows another view's design (Linked): its blocks cannot be changed here, only in the view it
    /// follows or after a fork.
    /// </summary>
    bool Linked { get; }

    /// <summary>The view a Linked view follows ("mobile"), else null.</summary>
    string? LinkedTo { get; }

    /// <summary>Whether the user holds a block permission such as "ads.place" for this item (the server still decides).</summary>
    bool HoldsPermission(string permission);

    /// <summary>The blocks of <paramref name="template"/> in <see cref="View"/>, in region order.</summary>
    IReadOnlyList<StudioBlock> Blocks(string template);

    /// <summary>The ids of the regions a block can be placed in, in the view ("main", "aside").</summary>
    IReadOnlyList<string> Regions { get; }

    /// <summary>The region the selection is in or is, else null.</summary>
    string? SelectedRegion { get; }

    /// <summary>
    /// Makes the Linked view Own (the studio's fork command), after which it can be arranged. False: the user may not
    /// (no right to change views) or the studio refused; the studio shows why.
    /// </summary>
    Task<bool> ForkAsync(CancellationToken cancellationToken = default);
}

/// <summary>One block of a template in the view.</summary>
/// <param name="PartId">The studio's part id ("block:ad-slot-3").</param>
/// <param name="RegionId">The region it is in ("main"), without the "region:" prefix.</param>
/// <param name="Index">Its position among the region's parts.</param>
/// <param name="Data">The block's data as the design holds it.</param>
/// <param name="Hidden">True when the view hides it (it is still in the design).</param>
public sealed record StudioBlock(string PartId, string RegionId, int Index, JsonElement Data, bool Hidden = false);

/// <summary>
/// The block contributions (<see cref="StudioBlockContributionAttribute"/>) other modules add to a studio. Like
/// <see cref="IStudioPanels"/>, the list comes from the user's catalog and is known before the contributing modules are
/// downloaded; the studio mounts an editor through <see cref="StudioPanels.RootComponent"/> with the contribution's id as
/// its key.
/// </summary>
public interface IStudioBlocks
{
    /// <summary>The block contributions for the studio <paramref name="studio"/> in order (<c>Order</c>, module id, id).</summary>
    IReadOnlyList<soft.square.net.Share.All.ShellContribution> BlocksFor(string studio);

    /// <summary>The contribution for one block template in a studio, or null.</summary>
    soft.square.net.Share.All.ShellContribution? FindBlock(string studio, string templateId);

    /// <summary>Raised when the list may have changed: sign-in, sign-out, a module loaded, unloaded or replaced.</summary>
    event Action? Changed;
}

/// <summary>
/// A module's own findings about the open design, shown in the studio's Problems list and checklists next to its own, with
/// <see cref="StudioProblem.Source"/> naming the module ("ads"). A source is registered while the module's component is
/// mounted (<see cref="IStudioProblemSources.Register"/>) and disposed with it.
/// </summary>
public interface IStudioProblemSource
{
    /// <summary>The problems now. Cheap: it is asked whenever the list is drawn.</summary>
    IReadOnlyList<StudioProblem> Problems();

    /// <summary>Raised when <see cref="Problems"/> may have changed.</summary>
    event Action? Changed;
}

/// <summary>The problem sources of this browser tab, per studio and item.</summary>
public interface IStudioProblemSources
{
    /// <summary>Registers a source for the item (the studio key and the context value, as <see cref="IStudioHandles"/>). Disposing it removes it.</summary>
    IDisposable Register(string studio, string contextValue, IStudioProblemSource source);

    /// <summary>The problems of every source registered for the item, in the order they were registered.</summary>
    IReadOnlyList<StudioProblem> For(string studio, string contextValue);

    /// <summary>Raised when a source is registered or removed, or one of them says its problems changed.</summary>
    event Action? Changed;
}

/// <summary>The host's <see cref="IStudioProblemSources"/>: an in-memory list per browser tab (scoped). Dependency free, so tests can use it.</summary>
public sealed class StudioProblemSourceRegistry : IStudioProblemSources
{
    private readonly List<Entry> _entries = [];
    private readonly Lock _gate = new();

    private sealed record Entry(string Studio, string ContextValue, IStudioProblemSource Source);

    public IDisposable Register(string studio, string contextValue, IStudioProblemSource source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(studio);
        ArgumentException.ThrowIfNullOrWhiteSpace(contextValue);
        ArgumentNullException.ThrowIfNull(source);
        var entry = new Entry(studio, contextValue, source);
        lock (_gate) _entries.Add(entry);
        source.Changed += Raise;
        Raise();
        return new Registration(this, entry);
    }

    public IReadOnlyList<StudioProblem> For(string studio, string contextValue)
    {
        List<IStudioProblemSource> sources;
        lock (_gate)
            sources = [.. _entries.Where(e => string.Equals(e.Studio, studio, StringComparison.OrdinalIgnoreCase)
                                              && string.Equals(e.ContextValue, contextValue, StringComparison.Ordinal)).Select(e => e.Source)];
        var all = new List<StudioProblem>();
        foreach (var source in sources)
        {
            try { all.AddRange(source.Problems()); }
            catch (Exception) { /* one module's mistake must not empty the list */ }
        }
        return all;
    }

    public event Action? Changed;

    private void Raise() => Changed?.Invoke();

    private sealed class Registration(StudioProblemSourceRegistry owner, Entry entry) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            bool removed;
            lock (owner._gate) removed = owner._entries.Remove(entry);
            entry.Source.Changed -= owner.Raise;
            if (removed) owner.Raise();
        }
    }
}
