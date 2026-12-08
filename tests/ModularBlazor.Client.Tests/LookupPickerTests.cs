using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions.Lookups;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// The lookup picker's results: a grid with a header row that names the shown columns in the user's language, a cell
/// under every header in every row, and a per-kind class on each cell for MudTail.
/// </summary>
public sealed class LookupPickerTests : BunitContext
{
    private const string PublicId = "92969b6f0c3e4f6aa1d2b3c4d5e6f708";

    private readonly FakeLookups _lookups = new();

    public LookupPickerTests()
    {
        Services.AddSingleton(typeof(IStringLocalizer<>), typeof(KeyLocalizer<>));
        Services.AddSingleton<ILookupService>(_lookups);
    }

    // content.posts as Content registers it: Arabic labels, PublicId shown as an id, a hidden column.
    private static LookupDescriptor Posts(IReadOnlyList<LookupColumn>? columns) => new(
        "content.posts", "content", "posts", "Posts", null, null, ["Title"],
        [new LookupFilterField("PublishedAt", "Published", "date", ["gte", "lte"])],
        columns?.Select(c => c.Name).ToList() ?? ["PublicId", "PublishedAt", "Live"], null, null, "/api/content/lookups/posts")
    {
        ColumnFields = columns
    };

    private static readonly IReadOnlyList<LookupColumn> PostColumns =
    [
        new("PublicId", "PublicId", "text") { Display = LookupColumnDisplay.Id, Labels = new Dictionary<string, string> { ["ar"] = "المعرّف العام" } },
        new("PublishedAt", "Published", "date"),                       // no "ar" label: the FilterOn label
        new("Live", "Live", "bool") { Labels = new Dictionary<string, string> { ["ar"] = "منشور الآن", ["en"] = "Live" } },
        new("Internal", "Internal", "text") { Display = LookupColumnDisplay.Hidden }
    ];

    private static LookupItem Post(string key, string text, string? publicId, string? publishedAt, string? live) => new(key, text)
    {
        Extra = new Dictionary<string, string?> { ["PublicId"] = publicId, ["PublishedAt"] = publishedAt, ["Live"] = live, ["Internal"] = "x" }
    };

    [Fact]
    public void A_header_row_names_the_shown_columns_in_the_users_language()
    {
        _lookups.Descriptor = Posts(PostColumns);
        _lookups.Items = [Post("35", "الميناء يعيد فتح أبوابه", PublicId, "2026-12-08T13:50:27+00:00", "true")];

        var picker = InCulture("ar", () => Render<LookupPicker>(p => p.Add(x => x.Lookup, "content.posts")));

        var grid = picker.Find("[role=grid]");
        grid.GetAttribute("aria-label").ShouldBe("Posts");
        grid.GetAttribute("aria-multiselectable").ShouldBe("false");
        grid.GetAttribute("style")!.ShouldContain("--lookup-columns: 3");
        grid.ClassList.ShouldContain("mud-lookup-picker__grid--columns");

        var headers = picker.FindAll(".mud-lookup-picker__head[role=row] [role=columnheader]");
        headers.Select(h => h.TextContent.Trim()).ShouldBe(["Selected", "Name", "المعرّف العام", "Published", "منشور الآن"]);
        headers[0].QuerySelector(".mud-sr-only").ShouldNotBeNull(); // the select column is named for screen readers only
        headers.Skip(2).Select(h => h.ClassList.Single(c => c.StartsWith("mud-lookup-picker__th--")))
            .ShouldBe(["mud-lookup-picker__th--id", "mud-lookup-picker__th--date", "mud-lookup-picker__th--bool"]);
        picker.Markup.ShouldNotContain("Internal");
    }

    [Fact]
    public void Every_row_has_a_cell_under_every_header_even_without_a_value()
    {
        _lookups.Descriptor = Posts(PostColumns);
        _lookups.Items =
        [
            Post("35", "Harbor reopens", PublicId, "2026-12-08T13:50:27+00:00", "true"),
            Post("36", "Draft", null, null, "false")
        ];

        var picker = InCulture("en-US", () => Render<LookupPicker>(p => p.Add(x => x.Lookup, "content.posts").Add(x => x.Multiple, true)));

        picker.Find("[role=grid]").GetAttribute("aria-multiselectable").ShouldBe("true");
        var headerCount = picker.FindAll("[role=columnheader]").Count;
        var rows = picker.FindAll(".mud-lookup-picker__row[role=row]");
        rows.Count.ShouldBe(2);
        rows.ShouldAllBe(r => r.QuerySelectorAll("[role=gridcell]").Length == headerCount);
        rows.ShouldAllBe(r => r.GetAttribute("aria-selected") == "false");

        var first = rows[0].QuerySelectorAll(".mud-lookup-picker__cell");
        first[0].ClassList.ShouldContain("mud-lookup-picker__cell--id");
        first[0].TextContent.Trim().ShouldBe("92969b6f…");
        first[1].ClassList.ShouldContain("mud-lookup-picker__cell--date");
        first[2].ClassList.ShouldContain("mud-lookup-picker__cell--bool");
        first[2].ClassList.ShouldNotContain("mud-lookup-picker__cell--no");
        first[2].QuerySelector(".mud-lookup-picker__mark")!.GetAttribute("aria-hidden").ShouldBe("true");
        first[2].QuerySelector(".mud-lookup-picker__flag.mud-sr-only")!.TextContent.ShouldBe("Yes");
        first[2].QuerySelector(".mud-lookup-picker__flag-label")!.TextContent.ShouldBe("Live");

        var second = rows[1].QuerySelectorAll(".mud-lookup-picker__cell");
        second[0].ClassList.ShouldContain("mud-lookup-picker__cell--empty");
        second[0].TextContent.ShouldBeEmpty();
        second[1].ClassList.ShouldContain("mud-lookup-picker__cell--empty");
        second[2].ClassList.ShouldContain("mud-lookup-picker__cell--no");
        second[2].QuerySelector(".mud-lookup-picker__mark")!.TextContent.ShouldBe("✗");
    }

    [Fact]
    public void A_lookup_without_columns_has_no_header()
    {
        _lookups.Descriptor = Posts([]) with { Columns = [] };
        _lookups.Items = [new LookupItem("1", "Sports")];

        var picker = Render<LookupPicker>(p => p.Add(x => x.Lookup, "content.posts"));

        picker.FindAll("[role=columnheader]").ShouldBeEmpty();
        picker.FindAll(".mud-lookup-picker__head").ShouldBeEmpty();
        picker.Find("[role=grid]").ClassList.ShouldNotContain("mud-lookup-picker__grid--columns");
        picker.Find("[role=grid]").HasAttribute("style").ShouldBeFalse();
        picker.Find(".mud-lookup-picker__row").QuerySelectorAll("[role=gridcell]").Length.ShouldBe(2);
    }

    [Fact]
    public void Only_hidden_columns_means_no_header()
    {
        _lookups.Descriptor = Posts([new LookupColumn("Internal", "Internal", "text") { Display = LookupColumnDisplay.Hidden }]);
        _lookups.Items = [Post("35", "Harbor reopens", PublicId, null, null)];

        var picker = Render<LookupPicker>(p => p.Add(x => x.Lookup, "content.posts"));

        picker.FindAll("[role=columnheader]").ShouldBeEmpty();
        picker.Find(".mud-lookup-picker__row").QuerySelectorAll("[role=gridcell]").Length.ShouldBe(2);
    }

    [Fact]
    public void An_older_catalog_names_columns_by_property_and_guesses_their_kind_from_the_results()
    {
        _lookups.Descriptor = Posts(null); // a host that predates ColumnFields: names only
        _lookups.Items = [Post("35", "Harbor reopens", PublicId, "2026-12-08", "true")];

        var picker = InCulture("en-US", () => Render<LookupPicker>(p => p.Add(x => x.Lookup, "content.posts")));

        var headers = picker.FindAll("[role=columnheader]").Skip(2).ToList();
        headers.Select(h => h.TextContent.Trim()).ShouldBe(["PublicId", "PublishedAt", "Live"]);
        headers.Select(h => h.ClassList.Single(c => c.StartsWith("mud-lookup-picker__th--")))
            .ShouldBe(["mud-lookup-picker__th--id", "mud-lookup-picker__th--date", "mud-lookup-picker__th--bool"]);
    }

    [Fact]
    public void Choosing_a_row_marks_it_selected()
    {
        _lookups.Descriptor = Posts(PostColumns);
        var item = Post("35", "Harbor reopens", PublicId, null, "true");
        _lookups.Items = [item];
        IReadOnlyList<LookupItem> selected = [];

        var picker = Render<LookupPicker>(p => p
            .Add(x => x.Lookup, "content.posts")
            .Add(x => x.SelectedChanged, (IReadOnlyList<LookupItem> s) => selected = s));
        picker.Find(".mud-lookup-picker__row input").Change(true);
        selected.Select(s => s.Key).ShouldBe(["35"]);

        picker.Render(p => p.Add(x => x.Selected, selected));
        picker.Find(".mud-lookup-picker__row").GetAttribute("aria-selected").ShouldBe("true");
    }

    [Fact]
    public void A_header_kind_follows_the_column()
    {
        LookupCells.KindOf(new LookupColumn("N", "N", "number")).ShouldBe("number");
        LookupCells.KindOf(new LookupColumn("K", "K", "key")).ShouldBe("text");
        LookupCells.KindOf(new LookupColumn("K", "K", "text") { Display = LookupColumnDisplay.Id }).ShouldBe("id");
        LookupCells.KindOf(new LookupColumn("K", "K", ""), PublicId).ShouldBe("id");
        LookupCells.KindOf(new LookupColumn("K", "K", ""), "12.5").ShouldBe("number");
        LookupCells.KindOf(new LookupColumn("K", "K", ""), null).ShouldBe("text");
    }

    private static T InCulture<T>(string name, Func<T> render)
    {
        var (culture, ui) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
        try { return render(); }
        finally { (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (culture, ui); }
    }

    private sealed class FakeLookups : ILookupService
    {
        public LookupDescriptor? Descriptor { get; set; }
        public IReadOnlyList<LookupItem> Items { get; set; } = [];

        public Task<IReadOnlyList<LookupDescriptor>> CatalogAsync(bool refresh = false, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LookupDescriptor>>(Descriptor is null ? [] : [Descriptor]);

        public Task<LookupDescriptor?> FindAsync(string key, CancellationToken ct = default) =>
            Task.FromResult(Descriptor?.Key == key ? Descriptor : null);

        public Task<LookupPage> SearchAsync(string key, LookupQuery query, CancellationToken ct = default) =>
            Task.FromResult(new LookupPage(Items, false, Items.Count));

        public Task<IReadOnlyList<LookupItem>> ResolveAsync(string key, IReadOnlyCollection<string> keys, IReadOnlyList<LookupFilter>? filters = null, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LookupItem>>([.. Items.Where(i => keys.Contains(i.Key))]);
    }

    private sealed class KeyLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
