using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using soft.square.net.ModularBlazor.Abstractions.MudTail;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>MudTailLinesGrid: the component and its columns first, numbers as text both ways, and nothing typed is lost to a render.</summary>
public sealed class LinesGridTests : BunitContext
{
    private static readonly DocumentColumn[] Columns =
    [
        new() { Key = "item", Title = "Item", Type = DocumentColumnType.Code, List = "items", ShowName = true, Required = true,
                Fill = new Dictionary<string, string> { ["price"] = "price" } },
        new() { Key = "quantity", Title = "Qty", Role = DocumentColumnRole.Quantity, PostRequired = true },
        new() { Key = "price", Title = "Price", Role = DocumentColumnRole.Price },
        new() { Key = "tax", Title = "Tax", Role = DocumentColumnRole.Tax, List = "taxes" },
        new() { Key = "total", Title = "Total", Type = DocumentColumnType.Total, Of = DocumentTotalOf.Gross },
    ];

    private static readonly Dictionary<string, IReadOnlyList<DocumentListItem>> Lists = new()
    {
        ["items"] = [new("SRV-1", "Consulting hour", new Dictionary<string, string> { ["price"] = "450.00" })],
        ["taxes"] = [new("VAT14", "VAT 14%", new Dictionary<string, string> { ["rate"] = "14" })],
    };

    private static readonly DocumentLine[] Lines =
    [
        new DocumentLine { Id = "a" }.With("item", "SRV-1").With("quantity", "2.000").With("price", "450.00").With("tax", "VAT14"),
        new DocumentLine { Id = "b", Locked = true }.With("item", "SRV-1").With("quantity", "1").With("price", "0.10"),
    ];

    private const string Typed = """
        {"rows":[{"id":"a","locked":false,"values":{"item":"SRV-1","quantity":"2.000","price":"450.00","tax":"VAT14"},"net":900,"tax":126,"total":1026.00},
                 {"id":null,"locked":false,"values":{"item":"SRV-1","quantity":"1.000","price":"1234567.89","tax":""},"net":1234567.89,"tax":0,"total":1234567.89}],
         "totals":{"lines":2,"net":1235467.89,"tax":126,"total":1235593.89}}
        """;

    private readonly BunitJSModuleInterop _runtime;
    private readonly BunitJSModuleInterop _grid;

    public LinesGridTests()
    {
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        _runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        _runtime.SetupVoid("ensurePlugin", "journal-entry-grid").SetVoidResult();
        _grid = _runtime.SetupModule(i => i.Identifier == "create");
        _grid.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<MudTailLinesGrid> Grid(Action<ComponentParameterCollectionBuilder<MudTailLinesGrid>>? more = null)
    {
        var cut = Render<MudTailLinesGrid>(p => { p.Add(x => x.Columns, Columns).Add(x => x.Rows, Lines).Add(x => x.Lists, Lists); more?.Invoke(p); });
        cut.WaitForAssertion(() => _runtime.Invocations["create"].ShouldHaveSingleItem());
        return cut;
    }

    private static Task Raise(IRenderedComponent<MudTailLinesGrid> cut, string name, string json = Typed) =>
        cut.InvokeAsync(() => cut.Instance.OnMudEvent(name, JsonDocument.Parse(json).RootElement));

    [Fact]
    public void Without_MudTail_it_says_so()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(false);
        var cut = Render<MudTailLinesGrid>(p => p.Add(x => x.Columns, Columns));
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("needs MudTail"));
    }

    [Fact]
    public void It_builds_the_lines_component_of_the_plugin_and_sends_columns_lists_and_text_numbers()
    {
        Grid(p => p.Add(x => x.Decimals, 3).Add(x => x.Label, "Invoice lines"));

        _runtime.Invocations["ensurePlugin"].ShouldHaveSingleItem();
        var create = _runtime.Invocations["create"].Single();
        create.Arguments[0].ShouldBe("document-lines-grid");
        var options = create.Arguments[2].ShouldBeOfType<Dictionary<string, object?>>();
        options["decimals"].ShouldBe(3);
        options["label"].ShouldBe("Invoice lines");

        var columns = JsonSerializer.SerializeToElement(options["columns"]);
        columns[0].GetProperty("type").GetString().ShouldBe("code");
        columns[0].GetProperty("showName").GetBoolean().ShouldBeTrue();
        columns[0].GetProperty("fill").GetProperty("price").GetString().ShouldBe("price");
        columns[1].GetProperty("role").GetString().ShouldBe("quantity");
        columns[1].TryGetProperty("type", out _).ShouldBeFalse("the grid takes the type from the role");
        columns[4].GetProperty("of").GetString().ShouldBe("gross");

        var lists = JsonSerializer.SerializeToElement(options["lists"]);
        lists.GetProperty("items")[0].GetProperty("price").GetString().ShouldBe("450.00");
        lists.GetProperty("taxes")[0].GetProperty("rate").GetString().ShouldBe("14");

        var rows = JsonSerializer.SerializeToElement(options["rows"]);
        rows[0].GetProperty("values").GetProperty("price").GetString().ShouldBe("450.00");
        rows[1].GetProperty("locked").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task A_post_gives_lines_with_exact_decimals_and_the_calculated_sums()
    {
        DocumentLines? posted = null;
        var cut = Grid(p => p.Add(x => x.OnPost, (DocumentLines d) => posted = d));

        await Raise(cut, "post");

        posted.ShouldNotBeNull();
        posted.Rows[0].Net.ShouldBe(900m);
        posted.Rows[0].Total.ShouldBe(1026.00m);
        posted.Rows[1].Decimal("price").ShouldBe(1234567.89m);
        posted.Rows[1].Text("item").ShouldBe("SRV-1");
        posted.Rows[1].Decimal("tax").ShouldBeNull();
        posted.Rows[1].Id.ShouldBeNull();
        posted.Totals.ShouldBe(new DocumentTotals(2, 1235467.89m, 126m, 1235593.89m));
    }

    [Fact]
    public async Task Pressing_Post_twice_posts_once()
    {
        var answer = new TaskCompletionSource();
        var calls = 0;
        var cut = Grid(p => p.Add(x => x.OnPost, (DocumentLines _) => { calls++; return answer.Task; }).Add(x => x.OnSave, (DocumentLines _) => calls++));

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
        DocumentLines? typed = null;
        var cut = Grid(p => p.Add(x => x.OnChange, (DocumentLines d) => typed = d));

        cut.Render(p => p.Add(x => x.Rows, Lines.Select(l => l with { }).ToList()));
        await Raise(cut, "change");
        cut.Render(p => p.Add(x => x.Label, "Again"));
        cut.Render(p => p.Add(x => x.Rows, typed!.Rows));
        _grid.Invocations["setRows"].ShouldBeEmpty();

        cut.Render(p => p.Add(x => x.Rows, [Lines[0]]));
        cut.WaitForAssertion(() => _grid.Invocations["setRows"].ShouldHaveSingleItem());
    }

    [Fact]
    public void New_lists_reach_the_grid_once()
    {
        var cut = Grid();
        var other = new Dictionary<string, IReadOnlyList<DocumentListItem>> { ["items"] = [new("X", "Other")] };

        cut.Render(p => p.Add(x => x.Lists, other));
        cut.Render(p => p.Add(x => x.Label, "Again"));

        cut.WaitForAssertion(() => _grid.Invocations["setLists"].ShouldHaveSingleItem());
    }

    [Fact]
    public async Task A_posted_document_stays_read_only_until_it_gets_other_lines()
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
    public async Task A_refusal_names_the_lines_and_columns()
    {
        DocumentRefusal? refusal = null;
        var cut = Grid(p => p.Add(x => x.OnRefused, (DocumentRefusal r) => refusal = r));
        await Raise(cut, "invalid", """
            {"errors":[{"row":1,"field":"item","code":"codeUnknown"}],"totals":{"lines":1,"net":5,"tax":0,"total":5}}
            """);
        refusal!.Errors.ShouldBe([new JournalProblem(1, "item", "codeUnknown")]);
        refusal.Totals.Total.ShouldBe(5m);
    }

    [Fact]
    public async Task Focusing_without_a_column_goes_to_the_first()
    {
        var cut = Grid();
        await cut.InvokeAsync(() => cut.Instance.FocusRowAsync(1));
        _grid.Invocations["focusRow"].Single().Arguments.ShouldBe([1, "item"]);
    }

    [Fact]
    public async Task Leaving_the_page_disposes_the_grid()
    {
        Grid();
        await DisposeComponentsAsync();
        _grid.Invocations["dispose"].ShouldHaveSingleItem();
    }
}
