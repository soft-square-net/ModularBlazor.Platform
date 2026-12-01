using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;

namespace soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;

/// <summary>One "a decision is waiting for you" notice. <paramref name="Item"/> is the live message's work item.</summary>
public sealed record DecisionNotice(DecisionRef Task, string? Item, string Title, Dictionary<string, string>? Titles);

/// <summary>The payload of <c>my-work.changed</c>: the item that changed, or none when it may be any of them.</summary>
public sealed record MyWorkChangedDto(string? Item);

/// <summary>
/// The notices on screen. A notice goes when its question no longer waits for this person: after a change of their work
/// list the owning module is asked again, since the change itself says nothing about the question.
/// </summary>
public sealed class DecisionNoticeList(Func<HttpClient> client)
{
    public const int Most = 3;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly List<DecisionNotice> _shown = [];

    public IReadOnlyList<DecisionNotice> Shown => _shown;

    /// <summary>The newest last; a newer one of the same question replaces the older.</summary>
    public void Add(DecisionNotice notice)
    {
        _shown.RemoveAll(n => n.Task == notice.Task);
        _shown.Add(notice);
        if (_shown.Count > Most) _shown.RemoveAt(0);
    }

    /// <summary>This notice only: not a newer one of the same question.</summary>
    public bool Remove(DecisionNotice notice) => _shown.RemoveAll(n => ReferenceEquals(n, notice)) > 0;

    public void Clear() => _shown.Clear();

    /// <summary>
    /// Reads the questions of the notices about <paramref name="item"/> again (all of them when null) and removes those
    /// this person can no longer answer. When the module cannot be asked, the notice stays. True when one was removed.
    /// </summary>
    public async Task<bool> RecheckAsync(string? item, CancellationToken ct = default)
    {
        var removed = false;
        foreach (var notice in _shown.Where(n => item is null || n.Item == item).ToArray())
            if (await IsOverAsync(notice.Task, ct))
                removed |= Remove(notice);
        return removed;
    }

    private async Task<bool> IsOverAsync(DecisionRef task, CancellationToken ct)
    {
        try
        {
            using var response = await client().GetAsync(task.Address, ct);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden) return true;
            if (!response.IsSuccessStatusCode) return false;
            var read = await response.Content.ReadFromJsonAsync<DecisionTaskDto>(Json, ct);
            return read is not null && (read.State != DecisionTaskDto.Open || !read.CanAnswer);
        }
        // Not signed in any more, or no connection: nothing is known. Opening the notice reads the question again.
        catch (Exception e) when (e is AccessTokenNotAvailableException or HttpRequestException or JsonException or OperationCanceledException)
        {
            return false;
        }
    }
}
