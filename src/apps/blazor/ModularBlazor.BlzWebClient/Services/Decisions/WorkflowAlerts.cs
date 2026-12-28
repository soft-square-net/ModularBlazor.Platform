namespace soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;

/// <summary>One workflow alert on screen: what happened (<see cref="Kind"/>, a key of <see cref="WorkflowAlerts"/>) and when.</summary>
public sealed record WorkflowAlert(string Kind, DateTimeOffset At);

/// <summary>
/// The alerts the newsroom workflow sends to a person's own live topic (<c>workflow.*</c>). Each says only that something
/// happened; the person finds the details where they work. The words are the client's (English and Arabic).
/// </summary>
public sealed class WorkflowAlerts
{
    public const int Most = 3;

    /// <summary>The message types the list shows, with the English words (the Arabic ones are in the client's i18n).</summary>
    public static readonly IReadOnlyDictionary<string, string> Texts = new Dictionary<string, string>
    {
        ["workflow.deadline-missed"] = "A deadline has passed",
        ["workflow.nobody-on-shift"] = "A task has nobody on shift to take it",
        ["workflow.task-failed"] = "A content's workflow run stopped with an error",
        ["workflow.task-reassigned"] = "A late task was given to someone else"
    };

    private readonly List<WorkflowAlert> _shown = [];

    public IReadOnlyList<WorkflowAlert> Shown => _shown;

    /// <summary>True when <paramref name="type"/> is an alert this list shows.</summary>
    public static bool Handles(string type) => Texts.ContainsKey(type);

    /// <summary>The newest last; a newer alert of the same kind replaces the older one.</summary>
    public void Add(string type, DateTimeOffset at)
    {
        if (!Handles(type)) return;
        _shown.RemoveAll(a => a.Kind == type);
        _shown.Add(new WorkflowAlert(type, at));
        if (_shown.Count > Most) _shown.RemoveAt(0);
    }

    public bool Remove(WorkflowAlert alert) => _shown.Remove(alert);

    public void Clear() => _shown.Clear();
}
