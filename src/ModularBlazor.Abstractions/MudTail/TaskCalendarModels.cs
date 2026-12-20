using System.Globalization;

namespace soft.square.net.ModularBlazor.Abstractions.MudTail;

public enum TaskCalendarView { Month, Week }

public enum TaskCalendarKind { Task, Shift }

/// <summary>A unit inside a shift, such as a till or a gate.</summary>
public sealed record CalendarUnit(string Id, string Title, string? Assignee = null);

/// <summary>One shift of a <see cref="CalendarShiftGroup"/>: a time block with its own person. It may run past midnight.</summary>
public sealed record CalendarShift
{
    public required string Id { get; init; }
    public required DateTime Start { get; init; }
    public required DateTime End { get; init; }

    /// <summary>Who works it; null takes the group's. Double bookings are counted per assignee.</summary>
    public string? Assignee { get; init; }

    public IReadOnlyList<CalendarUnit> Units { get; init; } = [];
}

/// <summary>An item of <see cref="MudTailTaskCalendar"/>: a <see cref="CalendarTask"/> or a <see cref="CalendarShiftGroup"/>.</summary>
public abstract record CalendarItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Assignee { get; init; }

    /// <summary>Adds the CSS class <c>tone-…</c>; MudTail ships no styles for it.</summary>
    public string? Tone { get; init; }

    public string? Notes { get; init; }
}

/// <summary>A task: all day, or at a time. A timed task without an end lasts an hour.</summary>
public sealed record CalendarTask : CalendarItem
{
    public required DateTime Start { get; init; }
    public DateTime? End { get; init; }

    /// <summary>Only the dates of <see cref="Start"/> and <see cref="End"/> count.</summary>
    public bool AllDay { get; init; }
}

/// <summary>The shifts of one period of a day, such as Morning or Night. A group without shifts is not shown.</summary>
public sealed record CalendarShiftGroup : CalendarItem
{
    public IReadOnlyList<CalendarShift> Shifts { get; init; } = [];
}

/// <summary>What was chosen: an item of the list, and the shift and unit when one of them was.</summary>
public sealed record TaskCalendarSelection(CalendarItem Item, CalendarShift? Shift = null, CalendarUnit? Unit = null);

/// <summary>The days now in view, both ends included, to load their items.</summary>
public sealed record TaskCalendarRange(TaskCalendarView View, DateOnly Date, DateOnly From, DateOnly To);

/// <summary>Writes the items as the task calendar reads them. Times are local, with no time zone.</summary>
internal static class TaskCalendarJson
{
    private static string Stamp(DateTime at, bool dayOnly = false) =>
        at.ToString(dayOnly ? "yyyy-MM-dd" : "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    public static object[] Items(IReadOnlyList<CalendarItem> items) => [.. items.Select(Item)];

    private static Dictionary<string, object?> Item(CalendarItem item)
    {
        var json = new Dictionary<string, object?>
        {
            ["id"] = item.Id,
            ["title"] = item.Title,
            ["assignee"] = item.Assignee,
            ["tone"] = item.Tone,
            ["notes"] = item.Notes,
        };
        switch (item)
        {
            case CalendarTask task:
                json["kind"] = "task";
                json["start"] = Stamp(task.Start, task.AllDay);
                json["end"] = task.End is { } end ? Stamp(end, task.AllDay) : null;
                break;
            case CalendarShiftGroup group:
                json["kind"] = "shift";
                json["shifts"] = group.Shifts.Select(s => new Dictionary<string, object?>
                {
                    ["id"] = s.Id,
                    ["start"] = Stamp(s.Start),
                    ["end"] = Stamp(s.End),
                    ["assignee"] = s.Assignee,
                    ["units"] = s.Units.Select(u => new Dictionary<string, object?> { ["id"] = u.Id, ["title"] = u.Title, ["assignee"] = u.Assignee }).ToArray(),
                }).ToArray();
                break;
        }
        return json;
    }
}
