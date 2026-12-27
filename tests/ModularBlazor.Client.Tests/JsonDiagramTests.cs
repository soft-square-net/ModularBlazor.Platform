using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using soft.square.net.ModularBlazor.Abstractions.MudTail;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>MudTailJsonDiagram: the plugin first, the text and options as given, a new text replaces the document.</summary>
public sealed class JsonDiagramTests : BunitContext
{
    private readonly BunitJSModuleInterop _runtime;
    private readonly BunitJSModuleInterop _viewer;

    public JsonDiagramTests()
    {
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        _runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        _runtime.SetupVoid("ensurePlugin", "json-diagram").SetVoidResult();
        _viewer = _runtime.SetupModule(i => i.Identifier == "create");
        _viewer.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Without_MudTail_it_says_so()
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(false);
        var cut = Render<MudTailJsonDiagram>();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("needs MudTail"));
    }

    [Fact]
    public void With_a_MudTail_that_lacks_the_plugin_it_says_so()
    {
        _runtime.SetupVoid("ensurePlugin", "json-diagram").SetException(new JSException("ensurePlugin is not a function"));
        var cut = Render<MudTailJsonDiagram>();
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("too old"));
        _runtime.Invocations["create"].ShouldBeEmpty();
    }

    [Fact]
    public void It_installs_the_plugin_and_creates_the_viewer_with_the_options()
    {
        var cut = Render<MudTailJsonDiagram>(p => p
            .Add(x => x.Json, """{"a":[1,2]}""").Add(x => x.View, JsonDiagramView.Graph).Add(x => x.ExpandDepth, 3)
            .Add(x => x.Label, "Response 200").Add(x => x.FileName, "orders").Add(x => x.Height, "400px"));
        cut.WaitForAssertion(() => _runtime.Invocations["create"].ShouldHaveSingleItem());

        _runtime.Invocations["ensurePlugin"].ShouldHaveSingleItem();
        var call = _runtime.Invocations["create"].Single();
        call.Arguments[0].ShouldBe("json-diagram");
        var options = (Dictionary<string, object?>)call.Arguments[2]!;
        options["text"].ShouldBe("""{"a":[1,2]}""");
        options["view"].ShouldBe("graph");
        options["expandDepth"].ShouldBe(3);
        options["label"].ShouldBe("Response 200");
        options["fileName"].ShouldBe("orders");
        options["height"].ShouldBe("400px");
        options.ContainsKey("direction").ShouldBeFalse(); // the page's direction (Arabic pages are right to left)
    }

    [Fact]
    public void A_new_text_replaces_the_document_and_the_same_text_changes_nothing()
    {
        var cut = Render<MudTailJsonDiagram>(p => p.Add(x => x.Json, "{}"));
        cut.WaitForAssertion(() => _runtime.Invocations["create"].ShouldHaveSingleItem());

        cut.Render(p => p.Add(x => x.Json, "{}"));
        _viewer.Invocations["setData"].ShouldBeEmpty();

        cut.Render(p => p.Add(x => x.Json, """{"b":1}"""));
        cut.WaitForAssertion(() => _viewer.Invocations["setData"].ShouldHaveSingleItem());
        _viewer.Invocations["setData"].Single().Arguments[0].ShouldBe("""{"b":1}""");
    }

    [Fact]
    public async Task The_viewer_is_disposed_with_the_page()
    {
        var cut = Render<MudTailJsonDiagram>(p => p.Add(x => x.Json, "{}"));
        cut.WaitForAssertion(() => _runtime.Invocations["create"].ShouldHaveSingleItem());
        await DisposeComponentsAsync();
        _viewer.Invocations["dispose"].ShouldHaveSingleItem();
    }
}
