using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions.MudTail;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>MudTailRichText: created through MudTail's runtime with the caller's level, changes both ways, a fallback without it.</summary>
public sealed class RichTextEditorTests : BunitContext
{
    public RichTextEditorTests() => Services.AddScoped<MudTailRuntime>();

    [Fact]
    public void Without_MudTail_the_HTML_is_a_text_area()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(false);
        string? changed = null;

        var cut = Render<MudTailRichText>(p => p.Add(x => x.Value, "<p>Hi</p>").Add(x => x.AriaLabel, "Body")
            .Add(x => x.ValueChanged, (string v) => changed = v));

        cut.WaitForAssertion(() => cut.Find("textarea.mud-richtext-fallback").GetAttribute("aria-label").ShouldBe("Body"));
        cut.Find("textarea").Change("<p>Bye</p>");
        changed.ShouldBe("<p>Bye</p>");
    }

    [Theory]
    [InlineData("full", "full")]
    [InlineData("Basic", "basic")]
    [InlineData("none", "none")]
    [InlineData("admin", "none")]
    [InlineData(null, "none")]
    public void An_unknown_level_offers_nothing(string? level, string expected)
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(false);
        Render<MudTailRichText>(p => p.Add(x => x.Level, level)).Instance.NormalizedLevel.ShouldBe(expected);
    }

    [Fact]
    public void It_creates_the_editor_with_the_level_and_passes_changes_both_ways()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        var runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        var editor = runtime.SetupModule(i => i.Identifier == "create");
        editor.SetupVoid("setValue", _ => true).SetVoidResult();
        editor.SetupVoid("setLevel", _ => true).SetVoidResult();
        string? changed = null;

        var cut = Render<MudTailRichText>(p => p
            .Add(x => x.Value, "<p>One</p>")
            .Add(x => x.Level, "basic")
            .Add(x => x.AriaLabel, "Body")
            .Add(x => x.ValueChanged, (string v) => changed = v));

        cut.WaitForAssertion(() => runtime.Invocations["create"].ShouldHaveSingleItem());
        var create = runtime.Invocations["create"].Single();
        create.Arguments[0].ShouldBe("richText");
        var options = create.Arguments[2].ShouldBeOfType<Dictionary<string, object?>>();
        options["value"].ShouldBe("<p>One</p>");
        options["level"].ShouldBe("basic");
        options["readOnly"].ShouldBe(false);
        options["ariaLabel"].ShouldBe("Body");

        // Typed in the editor: raised, and not sent back on the next render.
        cut.InvokeAsync(() => cut.Instance.OnMudEvent("change", JsonDocument.Parse("\"<p>Two</p>\"").RootElement));
        changed.ShouldBe("<p>Two</p>");
        cut.Render(p => p.Add(x => x.Value, "<p>Two</p>"));
        editor.Invocations["setValue"].ShouldBeEmpty();

        // Changed by the page: sent.
        cut.Render(p => p.Add(x => x.Value, "<p>Three</p>").Add(x => x.Level, "full"));
        cut.WaitForAssertion(() => editor.Invocations["setValue"].ShouldHaveSingleItem());
        editor.Invocations["setValue"].Single().Arguments.ShouldBe(new object?[] { "<p>Three</p>" });
        editor.Invocations["setLevel"].Single().Arguments.ShouldBe(new object?[] { "full" });
    }
}
