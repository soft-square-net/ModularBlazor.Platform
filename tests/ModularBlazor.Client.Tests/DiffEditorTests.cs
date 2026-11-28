using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using soft.square.net.ModularBlazor.Abstractions.MudTail;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>MudTailDiffEditor: created through MudTail's runtime, parameter changes pushed, a message without it.</summary>
public sealed class DiffEditorTests : BunitContext
{
    public DiffEditorTests() => Services.AddScoped<MudTailRuntime>();

    [Fact]
    public void Without_MudTail_it_says_so()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(false);

        var cut = Render<MudTailDiffEditor>(p => p.Add(x => x.Original, "a").Add(x => x.Modified, "b").Add(x => x.Height, "200px"));

        cut.Find(".mud-tail-diff").GetAttribute("style").ShouldBe("block-size:200px");
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("UI.MudTail"));
    }

    [Fact]
    public void It_creates_a_monaco_diff_and_pushes_changed_texts()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        var runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        var diff = runtime.SetupModule(i => i.Identifier == "create");
        diff.SetupVoid("setTexts", _ => true).SetVoidResult();
        diff.SetupVoid("setInline", _ => true).SetVoidResult();

        var cut = Render<MudTailDiffEditor>(p => p
            .Add(x => x.Original, "{\"a\":1}")
            .Add(x => x.Modified, "{\"a\":2}")
            .Add(x => x.Language, "json")
            .Add(x => x.OriginalLabel, "Version 3"));

        cut.WaitForAssertion(() => runtime.Invocations["create"].ShouldHaveSingleItem());
        var create = runtime.Invocations["create"].Single();
        create.Arguments[0].ShouldBe("monacoDiff");
        var options = create.Arguments[2].ShouldBeOfType<Dictionary<string, object?>>();
        options["original"].ShouldBe("{\"a\":1}");
        options["language"].ShouldBe("json");
        options["readOnly"].ShouldBe(true);
        options["originalLabel"].ShouldBe("Version 3");

        cut.Render(p => p.Add(x => x.Modified, "{\"a\":3}").Add(x => x.Inline, true));

        cut.WaitForAssertion(() => diff.Invocations["setInline"].ShouldHaveSingleItem());
        diff.Invocations["setTexts"].ShouldHaveSingleItem();
        diff.Invocations["setTexts"].Single().Arguments.ShouldBe(new object?[] { "{\"a\":1}", "{\"a\":3}" });
        diff.Invocations["setInline"].Single().Arguments.ShouldBe(new object?[] { true });
    }
}
