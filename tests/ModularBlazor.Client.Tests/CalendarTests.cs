using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions.MudTail;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>MudTailCalendar and MudTailTaskCalendar: the plugin first, parameters in, events back as typed values.</summary>
public sealed class CalendarTests : BunitContext
{
    private readonly BunitJSModuleInterop _runtime;
    private readonly BunitJSModuleInterop _handle;

    public CalendarTests()
    {
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        _runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        _runtime.SetupVoid("ensurePlugin", _ => true).SetVoidResult();
        _handle = _runtime.SetupModule(i => i.Identifier == "create");
        _handle.Mode = JSRuntimeMode.Loose;
    }

    private Dictionary<string, object?> Created(string plugin)
    {
        _runtime.Invocations["ensurePlugin"].ShouldHaveSingleItem().Arguments.ShouldBe([plugin]);
        var create = _runtime.Invocations["create"].ShouldHaveSingleItem();
        create.Arguments[0].ShouldBe(plugin);
        return create.Arguments[2].ShouldBeOfType<Dictionary<string, object?>>();
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

    private static readonly CalendarItem[] Items =
    [
        new CalendarTask { Id = "t1", Title = "Stock count", Start = new(2026, 7, 27, 9, 0, 0), End = new(2026, 7, 27, 11, 30, 0) },
        new CalendarShiftGroup
        {
            Id = "night", Title = "Night",
            Shifts = [new() { Id = "n1", Start = new(2026, 7, 27, 22, 0, 0), End = new(2026, 7, 28, 6, 0, 0), Assignee = "Omar", Units = [new("gate", "Main gate")] }],
        },
    ];

    [Fact]
    public void Without_MudTail_it_says_so()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(false);
        var cut = Render<MudTailCalendar>();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("needs MudTail"));
    }

    [Fact]
    public async Task A_picked_day_is_bound_and_survives_a_render_with_the_old_value()
    {
        DateOnly? picked = null;
        var cut = Render<MudTailCalendar>(p => p.Add(x => x.Value, new DateOnly(2026, 7, 1))
            .Add(x => x.ValueChanged, (DateOnly? d) => picked = d).Add(x => x.FirstDay, DayOfWeek.Saturday));
        var options = Created("calendar");
        options["value"].ShouldBe("2026-07-01");
        options["firstDay"].ShouldBe(6);

        await cut.InvokeAsync(() => cut.Instance.OnMudEvent("change", Json("""{"start":"2026-07-09","end":"2026-07-09"}""")));
        picked.ShouldBe(new DateOnly(2026, 7, 9));
        cut.Render(p => p.Add(x => x.Locale, "en"));
        _handle.Invocations["setValue"].ShouldBeEmpty();

        cut.Render(p => p.Add(x => x.Value, new DateOnly(2026, 8, 2)));
        cut.WaitForAssertion(() => _handle.Invocations["setValue"].ShouldHaveSingleItem().Arguments.ShouldBe(["2026-08-02"]));
    }

    [Fact]
    public async Task A_range_is_given_while_it_is_picked()
    {
        CalendarRange? range = null;
        var cut = Render<MudTailCalendar>(p => p.Add(x => x.Mode, CalendarMode.Range).Add(x => x.RangeChanged, (CalendarRange? r) => range = r));
        Created("calendar")["mode"].ShouldBe("range");

        await cut.InvokeAsync(() => cut.Instance.OnMudEvent("change", Json("""{"start":"2026-07-09","end":null}""")));
        range.ShouldBe(new CalendarRange(new DateOnly(2026, 7, 9), null));
    }

    [Fact]
    public void Items_go_out_as_local_stamps_and_only_when_they_change()
    {
        var cut = Render<MudTailTaskCalendar>(p => p.Add(x => x.Items, Items).Add(x => x.ShowTasks, false));
        var options = Created("task-calendar");
        options["kinds"].ShouldBe(new[] { "shift" });
        var items = JsonSerializer.SerializeToElement(options["items"]);
        items[0].GetProperty("kind").GetString().ShouldBe("task");
        items[0].GetProperty("end").GetString().ShouldBe("2026-07-27T11:30");
        items[1].GetProperty("shifts")[0].GetProperty("end").GetString().ShouldBe("2026-07-28T06:00");

        cut.Render(p => p.Add(x => x.Items, Items.ToList()));
        _handle.Invocations["setItems"].ShouldBeEmpty();
        cut.Render(p => p.Add(x => x.Items, [Items[0]]));
        cut.WaitForAssertion(() => _handle.Invocations["setItems"].ShouldHaveSingleItem());
    }

    [Fact]
    public async Task Events_give_the_page_its_own_objects()
    {
        TaskCalendarSelection? chosen = null;
        TaskCalendarRange? range = null;
        var cut = Render<MudTailTaskCalendar>(p => p.Add(x => x.Items, Items)
            .Add(x => x.OnUnitSelect, (TaskCalendarSelection s) => chosen = s)
            .Add(x => x.OnNavigate, (TaskCalendarRange r) => range = r));

        await cut.InvokeAsync(() => cut.Instance.OnMudEvent("unit", Json("""{"item":{"id":"night"},"shift":{"id":"n1"},"unit":{"id":"gate"}}""")));
        await cut.InvokeAsync(() => cut.Instance.OnMudEvent("navigate", Json("""{"view":"week","date":"2026-08-03","from":"2026-08-02","to":"2026-08-08"}""")));

        chosen!.Item.ShouldBeSameAs(Items[1]);
        chosen.Unit!.Title.ShouldBe("Main gate");
        range.ShouldBe(new TaskCalendarRange(TaskCalendarView.Week, new(2026, 8, 3), new(2026, 8, 2), new(2026, 8, 8)));
    }

    [Fact]
    public async Task Leaving_the_page_disposes_the_calendar()
    {
        Render<MudTailTaskCalendar>();
        await DisposeComponentsAsync();
        _handle.Invocations["dispose"].ShouldHaveSingleItem();
    }
}
