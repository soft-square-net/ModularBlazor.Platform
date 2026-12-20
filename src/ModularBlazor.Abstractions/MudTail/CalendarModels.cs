namespace soft.square.net.ModularBlazor.Abstractions.MudTail;

/// <summary>What <see cref="MudTailCalendar"/> picks: one day, or a range.</summary>
public enum CalendarMode { Single, Range }

/// <summary>A range of days, both ends included. A range being picked has no <paramref name="End"/> yet.</summary>
public sealed record CalendarRange(DateOnly? Start, DateOnly? End);
