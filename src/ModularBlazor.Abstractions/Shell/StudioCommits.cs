namespace soft.square.net.ModularBlazor.Abstractions.Shell;

/// <summary>
/// What a studio session tells other modules when the item it shows is saved, published or unpublished. Optional: a handle
/// (<see cref="IStudioHandle"/>) may also implement it, so the contract stays additive for studios that do not.
/// <code>
/// // in a contributed panel, once it has found the handle
/// if (handle is IStudioCommits commits) commits.Committed += OnCommitted;
/// ...
/// // in Dispose, and when the handle goes away (IStudioHandles.Changed)
/// if (handle is IStudioCommits commits) commits.Committed -= OnCommitted;
/// </code>
/// Raised in the browser tab that made the change, only after the server accepted it (never for a refused or failed call),
/// on the studio's UI thread. A subscriber removes its handler when it is disposed, as with <see cref="IStudioHandle.Changed"/>:
/// a handler left behind would keep its module loaded. A studio drops every handler when the session closes.
/// Server-side code does not see these: it reads the content's own events.
/// </summary>
public interface IStudioCommits
{
    /// <summary>Raised after the item was saved, published or unpublished from this session (<see cref="StudioCommitKinds"/>).</summary>
    event Action<StudioCommit>? Committed;
}

/// <summary>What happened (<see cref="StudioCommit.Kind"/>).</summary>
public static class StudioCommitKinds
{
    /// <summary>The design or a value of the item was saved (a draft: readers do not see it yet).</summary>
    public const string Saved = "saved";

    /// <summary>The design was published (readers see it); <see cref="StudioCommit.Republished"/> when one was already published.</summary>
    public const string Published = "published";

    /// <summary>The published design was taken down.</summary>
    public const string Unpublished = "unpublished";

    public static readonly IReadOnlyList<string> All = [Saved, Published, Unpublished];
}

/// <summary>What was committed (<see cref="StudioCommit.Target"/>).</summary>
public static class StudioCommitTargets
{
    /// <summary>The design (its views): Save, a template applied, a revision restored. Publish and Unpublish are always this.</summary>
    public const string Design = "design";

    /// <summary>A value of the content (a text on the canvas, a value in Properties), saved through the content's own API.</summary>
    public const string Values = "values";

    /// <summary>A display override (how a field is shown in this item).</summary>
    public const string Display = "display";

    public static readonly IReadOnlyList<string> All = [Design, Values, Display];
}

/// <summary>One save, publish or unpublish made in a studio session.</summary>
/// <param name="Kind">One of <see cref="StudioCommitKinds"/>.</param>
/// <param name="Target">One of <see cref="StudioCommitTargets"/>.</param>
/// <param name="Studio">The studio's key ("contentdesigner"), as <see cref="IStudioHandle.Studio"/>.</param>
/// <param name="ContextKey">The kind of item ("content.post"), as <see cref="IStudioHandle.ContextKey"/>.</param>
/// <param name="ContextValue">The item's id ("42"), as <see cref="IStudioHandle.ContextValue"/>.</param>
/// <param name="UserId">The signed-in user who made it (the tab's user), or null when the studio does not know them.</param>
/// <param name="Version">The stored version of what was committed after the commit (the design's, the content's), when known.</param>
/// <param name="Revision">The session's <see cref="IStudioHandle.Revision"/> at the time.</param>
/// <param name="View">The view shown (<see cref="StudioViews"/>).</param>
/// <param name="Culture">The culture of the content shown ("ar").</param>
/// <param name="At">When the server accepted it (UTC).</param>
/// <param name="Republished">Published: true when a design was already published (this replaced it).</param>
/// <param name="PartId">The part it was about (a text, a value's content, a display's block), when it was about one.</param>
public sealed record StudioCommit(
    string Kind,
    string Target,
    string Studio,
    string ContextKey,
    string ContextValue,
    string? UserId,
    long? Version,
    long Revision,
    string View,
    string Culture,
    DateTimeOffset At,
    bool Republished = false,
    string? PartId = null)
{
    /// <summary>A commit of <paramref name="handle"/>'s item, with its studio, item, revision, view and culture.</summary>
    public static StudioCommit Of(IStudioHandle handle, string kind, string target, string? userId, long? version, DateTimeOffset at,
        bool republished = false, string? partId = null)
    {
        ArgumentNullException.ThrowIfNull(handle);
        return new(kind, target, handle.Studio, handle.ContextKey, handle.ContextValue, userId, version, handle.Revision, handle.View,
            handle.Culture, at, republished, partId);
    }
}
