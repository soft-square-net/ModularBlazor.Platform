using System.Globalization;
using soft.square.net.ModularBlazor.Abstractions.Lookups;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>The lookup picker's result cells: values sent with the invariant culture, shown by type for the user.</summary>
public sealed class LookupCellsTests
{
    private static readonly CultureInfo Arabic = CultureInfo.GetCultureInfo("ar");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void A_date_is_shown_in_the_users_culture_with_the_whole_date_in_its_tooltip()
    {
        const string raw = "2026-12-08T13:50:27.3962250+00:00";
        var expected = DateTimeOffset.Parse(raw, CultureInfo.InvariantCulture).ToLocalTime();

        var cell = LookupCells.Format(new LookupColumn("PublishedAt", "Published", "date"), raw, "تاريخ النشر", Arabic)!;

        cell.Kind.ShouldBe("date");
        cell.Text.ShouldBe(expected.ToString("g", Arabic));
        cell.Text.ShouldNotContain("T13");
        cell.Title.ShouldBe($"تاريخ النشر: {expected.ToString("F", Arabic)}");
        LookupCells.Format(new LookupColumn("Day", "Day", "date"), "2026-01-05", "Day", English)!.Text.ShouldBe("1/5/2026");
    }

    [Fact]
    public void A_boolean_is_a_mark_with_the_columns_label()
    {
        var column = new LookupColumn("Live", "Live", "bool");
        LookupCells.Format(column, "true", "منشور", Arabic, "نعم", "لا").ShouldBe(new LookupCell("✓ منشور", "منشور: نعم", "bool") { Flag = true });
        LookupCells.Format(column, "false", "منشور", Arabic, "نعم", "لا").ShouldBe(new LookupCell("✗ منشور", "منشور: لا", "bool") { Flag = false });
    }

    [Fact]
    public void A_long_id_is_shortened_with_the_whole_id_in_its_tooltip()
    {
        const string publicId = "92969b6f0c3e4f6aa1d2b3c4d5e6f708";
        var cell = LookupCells.Format(new LookupColumn("PublicId", "PublicId", "text"), publicId, "Public id", English)!;
        cell.ShouldBe(new LookupCell("92969b6f…", $"Public id: {publicId}", "id"));

        // Declared as an id: shortened whatever it looks like.
        LookupCells.Format(new LookupColumn("Sku", "Sku", "text") { Display = "id" }, "SKU-000123-LONG", "Sku", English)!.Text.ShouldBe("SKU-0001…");
        // A slug or a sentence is not an id.
        LookupCells.Format(new LookupColumn("Slug", "Slug", "text"), "harbor-reopens-20261208082735", "Slug", English)!.Text
            .ShouldBe("harbor-reopens-20261208082735");
    }

    [Fact]
    public void A_hidden_column_or_an_empty_value_shows_nothing()
    {
        LookupCells.Format(new LookupColumn("Secret", "Secret", "text") { Display = "hidden" }, "x", "Secret", English).ShouldBeNull();
        LookupCells.Format(new LookupColumn("Note", "Note", "text"), null, "Note", English).ShouldBeNull();
        LookupCells.Format(new LookupColumn("Note", "Note", "text"), " ", "Note", English).ShouldBeNull();
    }

    [Fact]
    public void Without_column_types_each_value_is_guessed()
    {
        // A catalog recorded by an older host: names only.
        var descriptor = new LookupDescriptor("content.posts", "content", "posts", "Posts", null, null, ["Title"], [],
            ["PublicId", "PublishedAt", "Live"], null, null, "/api/content/lookups/posts");
        var columns = LookupCells.ColumnsOf(descriptor);
        columns.Select(c => (c.Name, c.Type)).ShouldBe([("PublicId", ""), ("PublishedAt", ""), ("Live", "")]);

        LookupCells.Format(columns[0], "92969b6f0c3e4f6aa1d2b3c4d5e6f708", "PublicId", English)!.Kind.ShouldBe("id");
        LookupCells.Format(columns[1], "2026-12-08T13:50:27.3962250+00:00", "PublishedAt", English)!.Kind.ShouldBe("date");
        LookupCells.Format(columns[2], "true", "Live", English)!.Text.ShouldBe("✓ Live");
        LookupCells.Guess("12.5").ShouldBe("number");
        LookupCells.Guess("Widget").ShouldBe("text");
    }

    [Fact]
    public void Labels_are_picked_by_culture_name_then_language()
    {
        var labels = new Dictionary<string, string> { ["ar"] = "النوع", ["fr-CA"] = "Genre (CA)" };
        LookupCells.LabelIn(labels, CultureInfo.GetCultureInfo("ar-EG")).ShouldBe("النوع");
        LookupCells.LabelIn(labels, CultureInfo.GetCultureInfo("fr-CA")).ShouldBe("Genre (CA)");
        LookupCells.LabelIn(labels, English).ShouldBeNull();
        LookupCells.LabelIn(null, English).ShouldBeNull();
    }
}
