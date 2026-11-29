using System.Text.Json;
using soft.square.net.WebApi.Contracts.Decisions;

namespace soft.square.net.WebApi.Tests.Decisions;

/// <summary>The fields a decision task may ask for, and what counts as an answer to them.</summary>
public sealed class DecisionSchemaTests
{
    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static IReadOnlyList<DecisionField> Read(string schema)
    {
        DecisionSchema.TryRead(Json(schema), out var fields, out var problems).ShouldBeTrue(string.Join(' ', problems));
        return fields;
    }

    private const string All = """
        {
          "type": "object",
          "additionalProperties": false,
          "required": ["reason", "when"],
          "properties": {
            "reason": { "type": "string", "x-multiline": true, "minLength": 3, "maxLength": 10,
                        "title": "Reason", "x-titles": { "ar": "السبب" }, "translatable": true },
            "note": { "type": "string" },
            "when": { "type": "string", "format": "date" },
            "at": { "type": "string", "format": "date-time" },
            "link": { "type": "string", "format": "uri", "pattern": "^https?://" },
            "count": { "type": "integer", "minimum": 1, "maximum": 5 },
            "score": { "type": "number" },
            "urgent": { "type": "boolean" },
            "desk": { "enum": ["news", "sport"], "x-enumTitles": { "news": { "en": "News", "ar": "الأخبار" } } }
          }
        }
        """;

    [Fact]
    public void The_supported_kinds_are_read_in_order_with_their_labels()
    {
        var fields = Read(All);

        fields.Select(f => f.Kind).ShouldBe([DecisionFieldKind.Multiline, DecisionFieldKind.Text, DecisionFieldKind.Date,
            DecisionFieldKind.DateTime, DecisionFieldKind.Url, DecisionFieldKind.Integer, DecisionFieldKind.Number,
            DecisionFieldKind.Boolean, DecisionFieldKind.Choice]);
        fields[0].Required.ShouldBeTrue();
        fields[1].Required.ShouldBeFalse();
        fields[0].Titles.ShouldBe(new Dictionary<string, string> { ["en"] = "Reason", ["ar"] = "السبب" }, ignoreOrder: true);
        fields[8].Options.ShouldBe(["news", "sport"]);
        fields[8].OptionTitles["news"]["ar"].ShouldBe("الأخبار");
    }

    [Fact]
    public void No_schema_means_no_fields()
    {
        DecisionSchema.TryRead(null, out var fields, out _).ShouldBeTrue();
        fields.ShouldBeEmpty();
        DecisionSchema.TryRead(Json("null"), out fields, out _).ShouldBeTrue();
        fields.ShouldBeEmpty();
    }

    [Theory]
    // Unsupported field types: refused when the task is defined, so a person never meets one.
    [InlineData("""{"type":"array","items":{"type":"string"}}""")]
    [InlineData("""{"type":"object","properties":{}}""")]
    [InlineData("""{"type":"null"}""")]
    [InlineData("""{"type":["string","null"]}""")]
    [InlineData("""{"type":"string","format":"email"}""")]
    [InlineData("""{"type":"string","pattern":"^a+$"}""")]
    [InlineData("""{"type":"string","contentMediaType":"text/html"}""")]
    [InlineData("""{"type":"string","x-reference":"content:post","refKind":"post"}""")]
    [InlineData("""{"type":"string","x-lookup":"identity:user"}""")]
    [InlineData("""{"$ref":"#/definitions/x"}""")]
    [InlineData("""{"type":"string","default":"x"}""")]
    [InlineData("""{"type":"string","const":"x"}""")]
    [InlineData("""{"type":"integer","enum":[1,2]}""")]
    [InlineData("""{"enum":[]}""")]
    [InlineData("""{"enum":["a","a"]}""")]
    [InlineData("""{"type":"boolean","minimum":1}""")]
    [InlineData("""{"type":"integer","maxLength":3}""")]
    [InlineData("""{"type":"integer","minimum":5,"maximum":1}""")]
    [InlineData("""{"type":"string","minLength":9,"maxLength":3}""")]
    [InlineData("""{}""")]
    public void An_unsupported_field_makes_the_whole_schema_unusable(string field)
    {
        var schema = Json("{\"type\":\"object\",\"properties\":{\"ok\":{\"type\":\"string\"},\"bad\":" + field + "}}");

        DecisionSchema.TryRead(schema, out var fields, out var problems).ShouldBeFalse();

        fields.ShouldBeEmpty();
        problems.ShouldNotBeEmpty();
        problems.ShouldAllBe(p => p.Contains("'bad'"));
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""{"type":"string"}""")]
    [InlineData("""{"type":"object"}""")]
    [InlineData("""{"type":"object","properties":{},"allOf":[]}""")]
    [InlineData("""{"type":"object","properties":{},"additionalProperties":true}""")]
    [InlineData("""{"type":"object","properties":{},"required":["missing"]}""")]
    [InlineData("""{"type":"object","properties":{"a b":{"type":"string"}}}""")]
    [InlineData("""{"type":"object","properties":{"a":{"type":"string"},"a":{"type":"string"}}}""")]
    public void An_unsupported_schema_is_refused(string schema) =>
        DecisionSchema.TryRead(Json(schema), out _, out _).ShouldBeFalse();

    [Fact]
    public void At_most_twenty_fields()
    {
        var properties = string.Join(',', Enumerable.Range(0, DecisionSchema.MaxFields + 1).Select(i => $"\"f{i}\":{{\"type\":\"string\"}}"));
        DecisionSchema.TryRead(Json("{\"type\":\"object\",\"properties\":{" + properties + "}}"), out _, out _).ShouldBeFalse();
    }

    private static string[] Errors(string answer) =>
        [.. DecisionSchema.Validate(Read(All), Json(answer)).Select(e => $"{e.Field}:{e.Code}")];

    [Fact]
    public void A_fitting_answer_has_no_errors()
    {
        Errors("""
            {"reason":"بسبب","when":"2026-11-29","at":"2026-11-29T10:00:00+03:00","link":"https://example.test/a",
             "count":5,"score":1.5,"urgent":false,"desk":"news","note":null}
            """).ShouldBeEmpty();
        Errors("""{"reason":"abc","when":"2026-02-28","note":""}""").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"when":"2026-11-29"}""", "reason:required")]
    [InlineData("""{"reason":"   ","when":"2026-11-29"}""", "reason:required")]
    [InlineData("""{"reason":"ab","when":"2026-11-29"}""", "reason:too-short")]
    [InlineData("""{"reason":"abcdefghijk","when":"2026-11-29"}""", "reason:too-long")]
    [InlineData("""{"reason":1,"when":"2026-11-29"}""", "reason:wrong-type")]
    [InlineData("""{"reason":"abc","when":"29/11/2026"}""", "when:not-a-date")]
    [InlineData("""{"reason":"abc","when":"2026-02-30"}""", "when:not-a-date")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","at":"2026-11-29T10:00:00"}""", "at:not-a-date")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","link":"javascript:alert(1)"}""", "link:not-a-url")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","link":"/relative"}""", "link:not-a-url")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","count":0}""", "count:too-small")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","count":6}""", "count:too-large")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","count":1.5}""", "count:wrong-type")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","count":"1"}""", "count:wrong-type")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","urgent":"yes"}""", "urgent:wrong-type")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","desk":"News"}""", "desk:not-an-option")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","extra":1}""", "extra:unknown-field")]
    [InlineData("""{"reason":"abc","when":"2026-11-29","reason":"abcd"}""", "reason:unknown-field")]
    public void A_wrong_answer_says_which_field_and_why(string answer, string expected) => Errors(answer).ShouldBe([expected]);

    [Fact]
    public void An_answer_that_is_no_object_is_refused_and_nothing_is_taken_when_there_are_no_fields()
    {
        Errors("""["reason"]""").ShouldBe([":wrong-type"]);
        DecisionSchema.Validate([], Json("""{"anything":1}""")).Single().Code.ShouldBe("unknown-field");
        DecisionSchema.Validate([], null).ShouldBeEmpty();
    }

    [Fact]
    public void Only_answered_fields_are_kept()
    {
        DecisionSchema.Answered(Json("""{"a":"x","b":null,"c":" ","d":0,"e":false}""")).Keys.Order()
            .ShouldBe(["a", "d", "e"]);
    }
}
