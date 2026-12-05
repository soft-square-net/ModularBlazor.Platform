using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions;

namespace soft.square.net.ModularBlazor.Client.Tests;

/// <summary>
/// The body of the platform's color and font pickers: theme tokens only, native radios in a named group, swatches hidden
/// from screen readers, and the choice reported.
/// </summary>
public sealed class ThemeTokenPickerTests : BunitContext
{
    public ThemeTokenPickerTests() => Services.AddSingleton(typeof(IStringLocalizer<>), typeof(KeyLocalizer<>));

    [Fact]
    public void It_offers_the_tokens_asked_for_as_a_named_radio_group()
    {
        var picker = Render<ThemeTokenPicker>(p => p
            .Add(x => x.Kind, ThemeTokenKind.Color)
            .Add(x => x.Values, ["accent", "#ff0000", "primary"])
            .Add(x => x.Selected, "primary")
            .Add(x => x.Legend, "Text color"));

        picker.Find("fieldset legend").TextContent.ShouldBe("Text color");
        var radios = picker.FindAll("input[type=radio]");
        radios.Select(r => r.GetAttribute("value")).ShouldBe(["accent", "primary"]); // never a raw color
        radios.Select(r => r.GetAttribute("name")).Distinct().ShouldHaveSingleItem();
        radios[1].HasAttribute("checked").ShouldBeTrue();
        picker.FindAll(".mb-theme-picker__option")[0].TextContent.ShouldContain("Accent");
        picker.FindAll(".mb-theme-picker__swatches").ShouldAllBe(s => s.GetAttribute("aria-hidden") == "true");
        picker.Find(".mb-theme-picker__swatch[data-theme=dark]").GetAttribute("style")!.ShouldContain("var(--mb-color-accent)");
    }

    [Fact]
    public void Choosing_reports_the_token_and_previews_it()
    {
        string? chosen = null;
        var picker = Render<ThemeTokenPicker>(p => p
            .Add(x => x.Kind, ThemeTokenKind.Font)
            .Add(x => x.SelectedChanged, (string? t) => chosen = t));

        picker.FindAll("input[type=radio]").Count.ShouldBe(ThemeTokens.Fonts.Count);
        picker.FindAll(".mb-theme-picker__preview").ShouldBeEmpty();

        picker.Find("input[value=serif]").Change("serif");

        chosen.ShouldBe("serif");
        picker.Find(".mb-theme-picker__preview").GetAttribute("style")!.ShouldContain("var(--mb-font-serif)");
        picker.Find(".mb-theme-picker__preview").GetAttribute("aria-live").ShouldBe("polite");
    }

    [Fact]
    public void None_clears_the_choice_when_allowed()
    {
        string? chosen = "accent";
        var picker = Render<ThemeTokenPicker>(p => p
            .Add(x => x.Kind, ThemeTokenKind.Color)
            .Add(x => x.Selected, "accent")
            .Add(x => x.AllowNone, true)
            .Add(x => x.SelectedChanged, (string? t) => chosen = t));

        picker.Find("input[value='']").Change("");

        chosen.ShouldBeNull();
    }

    private sealed class KeyLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);
        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));
        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
