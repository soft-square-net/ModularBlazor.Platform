using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions.MudTail;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>MudTailDataTable with ServerData: one page at a time, the newest query wins, and a failure is shown.</summary>
public sealed class DataTableServerTests : BunitContext
{
    private sealed record Invoice(int Id, string Number);

    private readonly BunitJSModuleInterop _runtime;
    private readonly BunitJSModuleInterop _table;

    public DataTableServerTests()
    {
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        _runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        _table = _runtime.SetupModule(i => i.Identifier == "create");
        _table.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<MudTailDataTable> Table(Func<DataTableQuery, CancellationToken, Task<DataTablePage>>? load)
    {
        var cut = Render<MudTailDataTable>(p => p.Add(x => x.Columns, [new { key = "number" }]).Add(x => x.ServerData, load));
        cut.WaitForAssertion(() => _runtime.Invocations["create"].ShouldHaveSingleItem());
        return cut;
    }

    private static Task Ask(IRenderedComponent<MudTailDataTable> cut, int requestId, int page = 1) =>
        cut.InvokeAsync(() => cut.Instance.OnMudEvent("query", JsonDocument.Parse($$$"""
            {"requestId":{{{requestId}}},"query":{},"filter":{"keyword":"rent","searchFields":null,"pageNumber":{{{page}}},"pageSize":25,
             "orderBy":["Date desc"],"filters":["Amount|gte|1000"]}}
            """).RootElement));

    private Dictionary<string, object?> Options() =>
        _runtime.Invocations["create"].Single().Arguments[2].ShouldBeOfType<Dictionary<string, object?>>();

    [Fact]
    public void Only_a_table_with_ServerData_asks_the_server()
    {
        Table(null);
        Options().ShouldNotContainKey("serverSide");
    }

    [Fact]
    public async Task It_answers_a_query_with_the_page_and_the_total()
    {
        DataTableQuery? asked = null;
        var cut = Table((q, _) => { asked = q; return Task.FromResult(new DataTablePage([new Invoice(7, "INV-7")], 480_000)); });
        Options()["serverSide"].ShouldBe(true);

        await Ask(cut, 3, page: 2);

        asked.ShouldNotBeNull();
        (asked.Keyword, asked.PageNumber, asked.PageSize).ShouldBe(("rent", 2, 25));
        asked.OrderBy.ShouldBe(["Date desc"]);
        asked.Filters.ShouldBe(["Amount|gte|1000"]);
        var answer = _table.Invocations["setPage"].ShouldHaveSingleItem().Arguments;
        answer[0].ShouldBe(3);
        answer[1].ShouldBeOfType<object[]>().ShouldBe([new Invoice(7, "INV-7")]);
        answer[2].ShouldBe(480_000L);
    }

    [Fact]
    public async Task A_newer_query_cancels_the_older_one_and_only_the_newer_is_answered()
    {
        var first = new TaskCompletionSource<DataTablePage>();
        var tokens = new List<CancellationToken>();
        var cut = Table((q, ct) =>
        {
            tokens.Add(ct);
            return q.PageNumber == 1 ? first.Task : Task.FromResult(new DataTablePage([], 0));
        });

        var older = Ask(cut, 1);
        await Ask(cut, 2, page: 2);
        tokens[0].IsCancellationRequested.ShouldBeTrue();
        tokens[1].IsCancellationRequested.ShouldBeFalse();
        first.SetResult(new DataTablePage([new Invoice(1, "late")], 1)); // a loader that ignores its token
        await older;

        _table.Invocations["setPage"].ShouldHaveSingleItem().Arguments[0].ShouldBe(2);
        _table.Invocations["failPage"].ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_is_shown_in_the_table_without_its_details()
    {
        var cut = Table((_, _) => throw new HttpRequestException("10.0.0.5 refused"));
        await Ask(cut, 4);
        _table.Invocations["failPage"].ShouldHaveSingleItem().Arguments.ShouldBe([4]);
        _table.Invocations["setPage"].ShouldBeEmpty();
    }

    [Fact]
    public async Task Reload_keeps_the_page_unless_the_first_is_asked_for()
    {
        var cut = Table((_, _) => Task.FromResult(new DataTablePage([], 0)));
        await cut.InvokeAsync(() => cut.Instance.ReloadAsync());
        _table.Invocations["reload"].ShouldHaveSingleItem();

        await cut.InvokeAsync(() => cut.Instance.ReloadAsync(firstPage: true));
        _table.Invocations["reload"].ShouldHaveSingleItem();
        var query = _table.Invocations["setQuery"].ShouldHaveSingleItem().Arguments[0].ShouldBeOfType<Dictionary<string, object?>>();
        query["pageNumber"].ShouldBe(1);

        await Should.ThrowAsync<InvalidOperationException>(() => cut.Instance.SetDataAsync(Array.Empty<object>()));
    }

    [Fact]
    public async Task Leaving_the_page_cancels_the_load()
    {
        var token = CancellationToken.None;
        var never = new TaskCompletionSource<DataTablePage>();
        var cut = Table((_, ct) => { token = ct; return never.Task; });
        var asking = Ask(cut, 1);

        await DisposeComponentsAsync();
        token.IsCancellationRequested.ShouldBeTrue();
        never.SetCanceled(Xunit.TestContext.Current.CancellationToken);
        await asking;
        _table.Invocations["failPage"].ShouldBeEmpty();
    }

    [Fact]
    public void The_query_string_is_what_PaginationFilter_binds()
    {
        new DataTableQuery("إيجار & more", null, 2, 25, ["Date desc", "Number"], ["Amount|gte|1000"]).ToQueryString()
            .ShouldBe($"Keyword={Uri.EscapeDataString("إيجار & more")}&PageNumber=2&PageSize=25&OrderBy=Date%20desc&OrderBy=Number&Filters=Amount%7Cgte%7C1000");
        new DataTableQuery(null, null, 1, 10, null, null).ToQueryString().ShouldBe("PageNumber=1&PageSize=10");
    }
}
