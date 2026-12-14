using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using soft.square.net.ModularBlazor.Abstractions.MudTail;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>MudTailJournalGrid: the plugin first, lines and amounts both ways, and nothing typed is lost to a render.</summary>
public sealed class JournalGridTests : BunitContext
{
    private static readonly JournalLine[] Lines =
    [
        new() { Id = "a", Account = "1010", Description = "Rent", Debit = 1234567.8900m },
        new() { Id = "b", Account = "2010", Credit = 1234567.89m, Locked = true },
    ];

    private const string Typed = """
        {"rows":[{"id":"a","account":"1010","accountName":"Cash","description":"Rent","debit":1234567.89,"credit":null,"locked":false},
                 {"id":null,"account":"2010","accountName":"Payables","description":"","debit":null,"credit":1234567.89,"locked":false}],
         "totals":{"lines":2,"debit":1234567.89,"credit":1234567.89,"difference":0,"balanced":true}}
        """;

    private readonly BunitJSModuleInterop _runtime;
    private readonly BunitJSModuleInterop _grid;

    public JournalGridTests()
    {
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        _runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        _runtime.SetupVoid("ensurePlugin", "journal-entry-grid").SetVoidResult();
        _grid = _runtime.SetupModule(i => i.Identifier == "create");
        _grid.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<MudTailJournalGrid> Grid(Action<ComponentParameterCollectionBuilder<MudTailJournalGrid>>? more = null)
    {
        var cut = Render<MudTailJournalGrid>(p => { p.Add(x => x.Rows, Lines); more?.Invoke(p); });
        cut.WaitForAssertion(() => _runtime.Invocations["create"].ShouldHaveSingleItem());
        return cut;
    }

    private static Task Raise(IRenderedComponent<MudTailJournalGrid> cut, string name, string json = Typed) =>
        cut.InvokeAsync(() => cut.Instance.OnMudEvent(name, JsonDocument.Parse(json).RootElement));

    [Fact]
    public void Without_MudTail_it_says_so()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(false);
        var cut = Render<MudTailJournalGrid>();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("needs MudTail"));
    }

    [Fact]
    public void With_a_MudTail_that_lacks_the_plugin_it_says_so()
    {
        _runtime.SetupVoid("ensurePlugin", "journal-entry-grid").SetException(new JSException("ensurePlugin is not a function"));
        var cut = Render<MudTailJournalGrid>();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("too old"));
        _runtime.Invocations["create"].ShouldBeEmpty();
    }

    [Fact]
    public void It_installs_the_plugin_and_sends_amounts_as_text()
    {
        Grid(p => p.Add(x => x.Accounts, [new JournalAccount("1010", "Cash")]).Add(x => x.Decimals, 3).Add(x => x.Label, "Opening"));

        _runtime.Invocations["ensurePlugin"].ShouldHaveSingleItem();
        var create = _runtime.Invocations["create"].Single();
        create.Arguments[0].ShouldBe("journal-entry-grid");
        var options = create.Arguments[2].ShouldBeOfType<Dictionary<string, object?>>();
        options["decimals"].ShouldBe(3);
        options["readOnly"].ShouldBe(false);
        options["posting"].ShouldBe(true);
        options["label"].ShouldBe("Opening");
        JsonSerializer.Serialize(options["accounts"]).ShouldBe("""[{"code":"1010","name":"Cash"}]""");
        var rows = JsonSerializer.SerializeToElement(options["rows"]);
        rows[0].GetProperty("debit").GetString().ShouldBe("1234567.8900");
        rows[0].GetProperty("credit").ValueKind.ShouldBe(JsonValueKind.Null);
        rows[1].GetProperty("locked").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_post_gives_exact_decimals()
    {
        JournalEntry? posted = null;
        var cut = Grid(p => p.Add(x => x.OnPost, (JournalEntry e) => posted = e));

        await Raise(cut, "post");

        posted.ShouldNotBeNull();
        posted.Rows[0].Debit.ShouldBe(1234567.89m);
        posted.Rows[0].AccountName.ShouldBe("Cash");
        posted.Rows[1].Id.ShouldBeNull();
        posted.Totals.ShouldBe(new JournalTotals(2, 1234567.89m, 1234567.89m, 0, true));
    }

    [Fact]
    public async Task Pressing_Post_twice_posts_once()
    {
        var answer = new TaskCompletionSource();
        var calls = 0;
        var cut = Grid(p => p.Add(x => x.OnPost, (JournalEntry _) => { calls++; return answer.Task; }).Add(x => x.OnSave, (JournalEntry _) => calls++));

        var first = Raise(cut, "post");
        await Raise(cut, "post");
        await Raise(cut, "save");
        calls.ShouldBe(1);

        answer.SetResult();
        await first;
        await Raise(cut, "post");
        calls.ShouldBe(2);
    }

    [Fact]
    public async Task A_render_with_the_same_lines_or_the_typed_ones_leaves_the_grid_alone()
    {
        JournalEntry? typed = null;
        var cut = Grid(p => p.Add(x => x.OnChange, (JournalEntry e) => typed = e));

        cut.Render(p => p.Add(x => x.Rows, Lines.Select(l => l with { }).ToList()));
        await Raise(cut, "change");
        cut.Render(p => p.Add(x => x.Label, "Again"));
        cut.Render(p => p.Add(x => x.Rows, typed!.Rows));
        _grid.Invocations["setRows"].ShouldBeEmpty();

        cut.Render(p => p.Add(x => x.Rows, [Lines[0]]));
        cut.WaitForAssertion(() => _grid.Invocations["setRows"].ShouldHaveSingleItem());
    }

    [Fact]
    public async Task Lines_set_from_code_survive_the_next_render()
    {
        var cut = Grid();
        await cut.InvokeAsync(() => cut.Instance.SetRowsAsync([]));
        cut.Render(p => p.Add(x => x.Label, "Again"));
        _grid.Invocations["setRows"].ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_posted_entry_stays_read_only_until_it_gets_other_lines()
    {
        var cut = Grid();
        await cut.InvokeAsync(() => cut.Instance.MarkPostedAsync());
        cut.Render(p => p.Add(x => x.Label, "Again"));
        _grid.Invocations["markPosted"].ShouldHaveSingleItem();
        _grid.Invocations["setReadOnly"].ShouldBeEmpty();

        cut.Render(p => p.Add(x => x.Rows, []));
        cut.WaitForAssertion(() => _grid.Invocations["setReadOnly"].Single().Arguments.ShouldBe([false]));
    }

    [Fact]
    public async Task A_refusal_names_the_lines()
    {
        JournalRefusal? refusal = null;
        var cut = Grid(p => p.Add(x => x.OnRefused, (JournalRefusal r) => refusal = r));
        await Raise(cut, "invalid", """
            {"errors":[{"row":1,"field":"account","code":"accountUnknown"}],"totals":{"lines":1,"debit":5,"credit":0,"difference":5,"balanced":false}}
            """);
        refusal!.Errors.ShouldBe([new JournalProblem(1, "account", "accountUnknown")]);
        refusal.Totals.Difference.ShouldBe(5);
    }

    [Fact]
    public async Task Leaving_the_page_disposes_the_grid()
    {
        Grid();
        await DisposeComponentsAsync();
        _grid.Invocations["dispose"].ShouldHaveSingleItem();
    }
}
