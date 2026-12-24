using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Share.All;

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

    /// <summary>The editor's options and handle, with a module that offers the user a keyword picker (or none).</summary>
    private (IRenderedComponent<MudTailRichText> Cut, Dictionary<string, object?> Options, BunitJSModuleInterop Editor) Created(bool keywordLinks = true)
    {
        JSInterop.Setup<bool>("moduleHost.isActive", "UI.MudTail").SetResult(true);
        var runtime = JSInterop.SetupModule(i => i.Identifier == "moduleHost.get");
        var editor = runtime.SetupModule(i => i.Identifier == "create");
        editor.SetupVoid("completePick", _ => true).SetVoidResult();
        editor.SetupVoid("setKeywordPicker", _ => true).SetVoidResult();
        var cut = Render<MudTailRichText>(p => p.Add(x => x.Value, "<p>Port of Alexandria</p>").Add(x => x.KeywordLinks, keywordLinks));
        cut.WaitForAssertion(() => runtime.Invocations["create"].ShouldHaveSingleItem());
        return (cut, runtime.Invocations["create"].Single().Arguments[2].ShouldBeOfType<Dictionary<string, object?>>(), editor);
    }

    private static Task AskAsync(IRenderedComponent<MudTailRichText> cut, string text) => cut.InvokeAsync(() =>
        cut.Instance.OnMudEvent("pickkeyword", JsonSerializer.SerializeToElement(new { requestId = "r1", text })));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)] // no module offers the user a keyword picker
    [InlineData(true, false, false)] // the page does not want keyword links
    public void Keyword_links_are_offered_when_a_module_offers_a_keyword_picker(bool provided, bool wanted, bool offered)
    {
        Services.AddSingleton<IModuleDialogs>(new KeywordPicker { Provided = provided });
        Created(wanted).Options["keywordPicker"].ShouldBe(offered);
    }

    [Fact]
    public void Without_the_hosts_dialogs_there_are_no_keyword_links() => Created().Options["keywordPicker"].ShouldBe(false);

    [Fact]
    public void A_picker_that_comes_later_brings_the_button()
    {
        var dialogs = new KeywordPicker { Provided = false };
        Services.AddSingleton<IModuleDialogs>(dialogs);
        var (cut, _, editor) = Created();

        dialogs.Provided = true;
        cut.Render();

        cut.WaitForAssertion(() => editor.Invocations["setKeywordPicker"].Single().Arguments.ShouldBe(new object?[] { true }));
    }

    [Fact]
    public async Task The_picker_opens_on_the_selected_words_and_the_link_keeps_the_keywords_id()
    {
        var dialogs = new KeywordPicker { Result = new PickerResult(["12"], [new PickedItem("12", "Alexandria")]) };
        Services.AddSingleton<IModuleDialogs>(dialogs);
        var (cut, _, editor) = Created();

        await AskAsync(cut, "Port of Alexandria");

        dialogs.Asked.ShouldNotBeNull().Search.ShouldBe("Port of Alexandria");
        dialogs.Asked.Multiple.ShouldBeFalse();
        var answer = editor.Invocations["completePick"].Single().Arguments;
        answer[0].ShouldBe("r1");
        JsonSerializer.Serialize(answer[1]).ShouldBe("""{"url":"/tags/12","text":"Alexandria"}""");
    }

    [Theory]
    [InlineData(false)] // canceled
    [InlineData(true)] // the module went away
    public async Task When_nothing_is_picked_the_editor_is_told_so(bool fails)
    {
        Services.AddSingleton<IModuleDialogs>(new KeywordPicker { Fails = fails });
        var (cut, _, editor) = Created();

        await AskAsync(cut, "Alexandria");

        editor.Invocations["completePick"].Single().Arguments.ShouldBe(new object?[] { "r1", null });
    }

    [Fact]
    public void Search_is_left_out_of_the_parameters_of_pickers_that_do_not_use_it()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonSerializer.Serialize(new PickerParameters(), web).ShouldNotContain("search");
        JsonSerializer.Serialize(new PickerParameters { Search = "Cairo" }, web).ShouldContain("\"search\":\"Cairo\"");
    }

    private sealed class KeywordPicker : IModuleDialogs
    {
        public bool Provided { get; set; } = true;
        public bool Fails { get; init; }
        public PickerResult? Result { get; init; }
        public PickerParameters? Asked { get; private set; }

        public bool IsAvailable(string dialogId) => Provided;

        public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) =>
            Provided && capability == PickerCapabilities.Keyword
                ? [new ModuleDialogInfo("Module.Keywords/pick-concepts", "Choose keywords", [capability])]
                : [];

        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null, CancellationToken cancellationToken = default)
        {
            if (Fails) throw new ModuleDialogException("gone");
            Asked = parameters as PickerParameters;
            return Task.FromResult(Result is null ? DialogResult.Cancel() : DialogResult.Ok(Result));
        }
    }
}
