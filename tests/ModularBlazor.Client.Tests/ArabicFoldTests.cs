using soft.square.net.ModularBlazor.Abstractions.Localization;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>The Arabic fold the lookup engine and the client share: which spellings compare equal, and highlight ranges.</summary>
public sealed class ArabicFoldTests
{
    [Theory]
    [InlineData("صورة", "صوره")]        // ة → ه
    [InlineData("إسلام", "اسلام")]       // إ → ا
    [InlineData("أحمد", "احمد")]         // أ → ا
    [InlineData("آباد", "اباد")]         // آ → ا
    [InlineData("مستشفى", "مستشفي")]     // ى → ي
    [InlineData("مسؤول", "مسوول")]       // ؤ → و
    [InlineData("رئيس", "رييس")]         // ئ → ي
    [InlineData("مُحَمَّد", "محمد")]       // tashkeel
    [InlineData("التحريـــر", "التحرير")]  // tatweel
    [InlineData("الرَّحْمٰن", "الرحمن")]    // superscript alef U+0670
    [InlineData("Photo 2026", "Photo 2026")]
    public void Fold_maps_variants_to_one_form(string text, string folded) => ArabicFold.Fold(text).ShouldBe(folded);

    [Fact]
    public void Fold_keeps_null_and_empty()
    {
        ArabicFold.Fold(null).ShouldBeNull();
        ArabicFold.Fold("").ShouldBe("");
    }

    [Theory]
    [InlineData("صورة الغلاف", "صوره")]
    [InlineData("إسلام آباد", "اسلام")]
    [InlineData("مُحَمَّد علي", "محمد")]
    [InlineData("محمد علي", "مُحَمَّد")]
    [InlineData("Photo of the day", "PHOTO")]
    public void Contains_ignores_spelling_diacritics_and_case(string text, string query) => ArabicFold.Contains(text, query).ShouldBeTrue();

    [Theory]
    [InlineData("صورة", "صور ة")]
    [InlineData("محمد", "")]
    [InlineData("محمد", "ـَ")]
    [InlineData(null, "محمد")]
    public void Contains_is_false_for_no_match_or_an_empty_query(string? text, string query) => ArabicFold.Contains(text, query).ShouldBeFalse();

    [Fact]
    public void Matches_are_ranges_of_the_original_text_with_the_marks_of_the_last_letter()
    {
        const string text = "قال مُحَمَّدٌ: محمد";
        var matches = ArabicFold.Matches(text, "محمد");

        matches.Count.ShouldBe(2);
        text[matches[0].Start..matches[0].End].ShouldBe("مُحَمَّدٌ");
        text[matches[1].Start..matches[1].End].ShouldBe("محمد");
    }

    [Fact]
    public void Matches_map_folded_letters_back_to_the_original_ones()
    {
        const string text = "مدينة إسلام آباد";
        var match = ArabicFold.Matches(text, "اسلام اباد").ShouldHaveSingleItem();
        text.Substring(match.Start, match.Length).ShouldBe("إسلام آباد");
    }

    [Fact]
    public void Matches_do_not_overlap() =>
        ArabicFold.Matches("ااا", "اا").Select(m => (m.Start, m.Length)).ShouldBe([(0, 2)]);
}
