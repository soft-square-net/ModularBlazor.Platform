using System.Text.Json;
using soft.square.net.ModularBlazor.BlzWebClient.Services.Decisions;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>What the decision dialog sends, and which links and messages it follows to a task.</summary>
public sealed class DecisionFormTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static DecisionForm Form() => DecisionForm.TryCreate(Json("""
        {"type":"object","required":["sure","count"],"properties":{
          "sure":{"type":"boolean"},"maybe":{"type":"boolean"},
          "count":{"type":"integer"},"score":{"type":"number"},
          "at":{"type":"string","format":"date-time"},"note":{"type":"string","x-multiline":true}}}
        """))!;

    [Fact]
    public void A_task_with_a_field_this_page_cannot_show_gets_no_form()
    {
        Assert.Null(DecisionForm.TryCreate(Json("""{"type":"object","properties":{"x":{"type":"array"}}}""")));
        Assert.Empty(DecisionForm.TryCreate(null)!.Fields);
        Assert.Null(DecisionForm.TryCreate(null)!.Build().Fields);
    }

    [Fact]
    public void Only_what_was_answered_is_sent_and_a_required_yes_or_no_left_unticked_is_no()
    {
        var form = Form();
        form.SetText("count", " 3 ");
        form.SetText("note", "  ");

        var (fields, errors) = form.Build();

        Assert.Empty(errors);
        Assert.Equal("""{"sure":false,"count":3}""", fields!.Value.GetRawText());
    }

    [Fact]
    public void Numbers_may_be_typed_with_arabic_digits()
    {
        var form = Form();
        form.SetText("count", "١٢");
        form.SetText("score", "۳٫۵");

        var (fields, errors) = form.Build();

        Assert.Empty(errors);
        Assert.Equal(12, fields!.Value.GetProperty("count").GetInt32());
        Assert.Equal(3.5m, fields.Value.GetProperty("score").GetDecimal());
    }

    [Fact]
    public void What_is_not_a_number_is_reported_not_dropped()
    {
        var form = Form();
        form.SetText("count", "three");

        Assert.Equal(("count", "wrong-type"), form.Build().Errors.Select(e => (e.Field, e.Code)).Single());
    }

    [Fact]
    public void A_local_date_and_time_gets_the_browsers_offset()
    {
        var form = Form();
        form.SetText("count", "1");
        form.SetText("at", "2026-11-29T10:30");

        var (fields, errors) = form.Build();

        Assert.Empty(errors);
        var at = DateTimeOffset.Parse(fields!.Value.GetProperty("at").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(new DateTime(2026, 11, 29, 10, 30, 0), at.DateTime);
        Assert.Equal(TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 11, 29, 10, 30, 0)), at.Offset);
    }

    [Theory]
    [InlineData("elsa:decision:abc-1", "my-work/decisions/elsa/abc-1", "elsa", "abc-1")]
    [InlineData("elsa:decision:abc-1", null, "elsa", "abc-1")]
    [InlineData("elsa:decision:a:b", "my-work/decisions/flows/a%3Ab", "flows", "a:b")]
    [InlineData("elsa:decision:abc", "https://evil.test/x", "elsa", "abc")]
    public void A_message_names_its_task_by_its_page_or_its_item(string item, string? page, string module, string id) =>
        Assert.Equal(new DecisionRef(module, id), DecisionRef.From(item, page));

    [Theory]
    [InlineData("elsa:post:1", null)]
    [InlineData("elsa:decision:..", null)]
    [InlineData("elsa:decision:a/b", null)]
    [InlineData("../x:decision:1", null)]
    [InlineData(null, "my-work/decisions/elsa/..%2F..%2Fadmin")]
    [InlineData(null, "my-work/decisions/elsa/1/answer")]
    [InlineData(null, null)]
    public void Nothing_that_could_change_the_api_address_is_followed(string? item, string? page) =>
        Assert.Null(DecisionRef.From(item, page));

    [Fact]
    public void The_address_is_built_from_safe_parts_only()
    {
        Assert.Equal("api/elsa/decisions/a%3A1", new DecisionRef("elsa", "a:1").Address);
        Assert.False(new DecisionRef("elsa/..", "1").IsSafe);
        Assert.False(new DecisionRef("elsa", "...").IsSafe);
    }

    [Fact]
    public void Texts_follow_the_language_then_english_then_any()
    {
        var texts = new Dictionary<string, string> { ["en"] = "Approve", ["ar"] = "موافقة" };
        Assert.Equal("موافقة", DecisionForm.Localized(texts, "ar", "x"));
        Assert.Equal("Approve", DecisionForm.Localized(texts, "fr", "x"));
        Assert.Equal("Oui", DecisionForm.Localized(new Dictionary<string, string> { ["fr"] = "Oui" }, "ar", "x"));
        Assert.Equal("approve", DecisionForm.Localized(null, "ar", "approve"));
    }
}
