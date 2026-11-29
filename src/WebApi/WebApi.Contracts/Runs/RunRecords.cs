using soft.square.net.WebApi.Contracts.WorkItems;

namespace soft.square.net.WebApi.Contracts.Runs;

/// <summary>A record a module owns that a process runs for: <c>content:post:42</c>.</summary>
/// <param name="Module">The owning module's id, which is also the route prefix its API is served under.</param>
/// <param name="Type">The kind of record in it (lowercase, a-z, 0-9, '-').</param>
public sealed record RunRecordRef(string Module, string Type, string Id)
{
    public const int MaxIdLength = 128;

    public override string ToString() => $"{Module}:{Type}:{Id}";

    /// <summary>Reads <c>module:type:id</c>, only when every part may safely be part of an address.</summary>
    public static bool TryParse(string? text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out RunRecordRef? record)
    {
        record = null;
        if (!WorkItemRef.TryParse(text, out var item)) return false;
        var candidate = new RunRecordRef(item.Module, item.Type, item.Id);
        if (!candidate.IsValid) return false;
        record = candidate;
        return true;
    }

    public bool IsValid => WorkItemRef.TryParse(ToString(), out var parsed) && parsed.Module == Module && parsed.Type == Type &&
        parsed.Id == Id && IsSafeId(Id);

    /// <summary>
    /// Letters, digits, '-', '_', '.' and ':' only, and not dots alone: an id goes into an address, where "..", "/" and
    /// their encoded forms would lead somewhere else.
    /// </summary>
    public static bool IsSafeId(string? id) =>
        id is { Length: > 0 and <= MaxIdLength } && id.Any(c => c != '.') &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or ':');
}

/// <summary>
/// Whether the current caller may see a process's run: they may see the run's record <b>as the record's own module
/// says</b>, and the run belongs to that record, <b>as the same module says</b>. The module that runs processes knows
/// neither, and takes neither from the client.
/// <para>
/// <b>The record's module</b> answers, as the caller, on
/// <c>GET /api/{prefix}/run-records/{type}/{id}/runs/{runId}</c> (<see cref="Path"/>): <b>204</b> only when the caller
/// may see the record exactly as its own pages decide it <i>and</i> the record's stored run is that one; anything else,
/// <b>404</b>, whichever of the two failed. A module without the route shows no runs.
/// </para>
/// <para>
/// Seeing a run through this check is for a view made for it (what happened and when), never for the run's definition,
/// its stored state, or what its steps took in or gave out.
/// </para>
/// </summary>
public interface IRunRecordAccess
{
    /// <summary>
    /// True only when the record's module answered 204. False for everything else: no signed-in caller, a bad
    /// reference, a module that is not installed or does not answer.
    /// </summary>
    Task<bool> MayViewRunAsync(RunRecordRef record, string runId, CancellationToken ct = default);

    /// <summary>The route a record's module serves, relative to its prefix.</summary>
    public const string Route = "run-records/{type}/{id}/runs/{runId}";

    /// <summary>The address under the module's route prefix (no leading '/').</summary>
    public static string Path(string type, string id, string runId) =>
        $"run-records/{Uri.EscapeDataString(type)}/{Uri.EscapeDataString(id)}/runs/{Uri.EscapeDataString(runId)}";
}
