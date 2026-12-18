using System.Globalization;
using System.Text.Json;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Share.All;
using soft.square.net.WebApi.Modules.Core.ClientModules;

namespace soft.square.net.ClientModules.Tests;

/// <summary>Pickers found by capability (IModuleDialogs.FindProvider, PickAsync) and the standard picker JSON.</summary>
public sealed class PickerTests
{
    /// <summary>Implements only what IModuleDialogs had before capabilities: the new members must have defaults.</summary>
    private class OldDialogs : IModuleDialogs
    {
        public List<(string Id, object? Parameters)> Shown { get; } = [];
        public DialogResult Next { get; set; } = DialogResult.Cancel();

        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Shown.Add((dialogId, parameters));
            return Task.FromResult(Next);
        }

        public bool IsAvailable(string dialogId) => true;
    }

    private sealed class CatalogDialogs(params ModuleDialogInfo[] dialogs) : OldDialogs, IModuleDialogs
    {
        public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) => dialogs.Where(d => d.HasCapability(capability)).ToList();
    }

    [Fact]
    public void An_implementation_without_capabilities_finds_none()
    {
        IModuleDialogs dialogs = new OldDialogs();
        dialogs.FindProviders(PickerCapabilities.Asset).ShouldBeEmpty();
        dialogs.FindProvider(PickerCapabilities.Asset).ShouldBeNull();
    }

    [Fact]
    public void FindProvider_is_the_first_provider()
    {
        IModuleDialogs dialogs = new CatalogDialogs(
            new ModuleDialogInfo("Module.Storage/pick-asset", null, [PickerCapabilities.Asset]),
            new ModuleDialogInfo("Module.Taxonomy/pick-term", null, [PickerCapabilities.Term]));

        dialogs.FindProvider(PickerCapabilities.Term).ShouldBe("Module.Taxonomy/pick-term");
        dialogs.FindProvider(PickerCapabilities.Keyword).ShouldBeNull();
    }

    [Fact]
    public async Task PickAsync_sends_the_standard_parameters_and_reads_the_standard_result()
    {
        var dialogs = new CatalogDialogs(new ModuleDialogInfo("Module.Storage/pick-asset", null, [PickerCapabilities.Asset]))
        {
            Next = DialogResult.Ok(new { ids = new[] { "7" }, items = new[] { new { id = "7", text = "logo.png", thumbnailUrl = "t/7.png" } } })
        };

        var picked = await ((IModuleDialogs)dialogs).PickAsync(PickerCapabilities.Asset,
            new PickerParameters(Multiple: true, Selected: ["3"], Accept: "image/*", PublicOnly: true));

        picked.ShouldNotBeNull();
        picked.Ids.ShouldBe(["7"]);
        picked.Items.ShouldHaveSingleItem().ShouldBe(new PickedItem("7", "logo.png", "t/7.png"));

        var (id, parameters) = dialogs.Shown.ShouldHaveSingleItem();
        id.ShouldBe("Module.Storage/pick-asset");
        DialogResult.ToJson(parameters)!.Value.GetRawText()
            .ShouldBe("""{"multiple":true,"selected":["3"],"accept":"image/*","publicOnly":true}""");
    }

    [Fact]
    public async Task PickAsync_returns_null_when_canceled_and_throws_without_a_provider()
    {
        IModuleDialogs dialogs = new CatalogDialogs(new ModuleDialogInfo("Module.Storage/pick-asset", null, [PickerCapabilities.Asset]));
        (await dialogs.PickAsync(PickerCapabilities.Asset)).ShouldBeNull();
        await Should.ThrowAsync<ModuleDialogException>(() => dialogs.PickAsync(PickerCapabilities.Concept));
    }

    private sealed class Permissions(bool loaded, params string[] held) : soft.square.net.ModularBlazor.Abstractions.Shell.IUserPermissions
    {
        public bool IsLoaded => loaded;
        public event Action? Changed { add { } remove { } }
        public bool Has(string permission) => held.Contains(permission);
        public bool HasAny(IEnumerable<string> permissions) => permissions.Any(Has);
    }

    private static readonly ModuleDialogInfo HostPicker = new("platform/pick-user", "Choose a person", [PickerCapabilities.User]);

    [Fact]
    public void A_modules_provider_comes_before_the_hosts_own()
    {
        var order = DialogProviders.Order(PickerCapabilities.User,
            [new ModuleDialogInfo("Module.Organization/pick-user", null, [PickerCapabilities.User]),
             new ModuleDialogInfo("Module.Storage/pick-asset", null, [PickerCapabilities.Asset])],
            [HostPicker], new Permissions(loaded: true));

        order.Select(d => d.Id).ShouldBe(["Module.Organization/pick-user", "platform/pick-user"]);
    }

    [Fact]
    public void The_hosts_provider_is_the_fallback_when_no_module_provides_the_capability()
    {
        DialogProviders.Order(PickerCapabilities.User, [], [HostPicker], null).ShouldHaveSingleItem().Id.ShouldBe("platform/pick-user");
        DialogProviders.Order(PickerCapabilities.Asset, [], [HostPicker], null).ShouldBeEmpty();
        DialogProviders.Order(" ", [], [HostPicker], null).ShouldBeEmpty();
    }

    [Fact]
    public void A_provider_with_permissions_is_offered_only_to_users_who_hold_one()
    {
        ModuleDialogInfo[] modules = [new("Module.Organization/pick-user", null, [PickerCapabilities.User], ["org.read", "org.manage"])];

        DialogProviders.Order(PickerCapabilities.User, modules, [HostPicker], new Permissions(loaded: true, "org.manage"))
            .First().Id.ShouldBe("Module.Organization/pick-user");
        DialogProviders.Order(PickerCapabilities.User, modules, [HostPicker], new Permissions(loaded: true, "content.read"))
            .ShouldHaveSingleItem().Id.ShouldBe("platform/pick-user");
        // Not loaded yet, or no permission service: the next provider, never one the user may not use.
        DialogProviders.Order(PickerCapabilities.User, modules, [HostPicker], new Permissions(loaded: false, "org.read"))
            .ShouldHaveSingleItem().Id.ShouldBe("platform/pick-user");
        DialogProviders.Order(PickerCapabilities.User, modules, [HostPicker], null)
            .ShouldHaveSingleItem().Id.ShouldBe("platform/pick-user");
    }

    [Fact]
    public void A_provider_comes_with_its_title_in_the_users_language()
    {
        // As the client reads what the server inspected: Storage shows the title on a button before Media is loaded.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var inspected = new ClientModuleDialog("Module.Media/search", "Search", ["storage:search"])
        {
            Titles = new Dictionary<string, string> { ["ar"] = "بحث" }
        };
        var read = JsonSerializer.Deserialize<ModuleDialogInfo>(JsonSerializer.Serialize(inspected, web), web)!;

        TitleIn("ar-EG").ShouldBe("بحث");
        TitleIn("en-US").ShouldBe("Search");
        TitleIn("fr").ShouldBe("Search"); // not translated: the English text

        string? TitleIn(string culture)
        {
            var previous = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            try { return DialogProviders.Order("storage:search", [read], [], null).ShouldHaveSingleItem().Title; }
            finally { CultureInfo.CurrentUICulture = previous; }
        }
    }

    [Fact]
    public void A_user_picker_takes_a_unit_and_returns_the_email_as_detail()
    {
        DialogResult.ToJson(new PickerParameters(Multiple: false, Selected: ["u1"], UnitId: "unit-7"))!.Value.GetProperty("unitId").GetString()
            .ShouldBe("unit-7");

        var result = DialogResult.Ok(new { ids = new[] { "u1" }, items = new[] { new { id = "u1", text = "Mona Ali", detail = "mona@acme.test" } } })
            .As<PickerResult>()!;
        result.Items.ShouldHaveSingleItem().ShouldBe(new PickedItem("u1", "Mona Ali", Detail: "mona@acme.test"));
    }
    [Fact]
    public void A_color_or_font_picker_takes_the_tokens_offered_and_answers_a_token()
    {
        PickerCapabilities.Color.ShouldBe("picker:color");
        PickerCapabilities.Font.ShouldBe("picker:font");
        DialogResult.ToJson(new PickerParameters(Selected: ["accent"], Values: ["primary", "accent"]))!.Value.GetRawText()
            .ShouldBe("""{"multiple":false,"selected":["accent"],"accept":null,"publicOnly":null,"values":["primary","accent"]}""");
        // Without values (every token): not written, so older pickers read the same JSON as before.
        DialogResult.ToJson(new PickerParameters())!.Value.TryGetProperty("values", out _).ShouldBeFalse();

        // DynamicFields sends its own JSON (it does not need this package's newer types): the picker reads it.
        var sent = DialogResult.ToJson(new { multiple = false, selected = new[] { "serif" }, values = new[] { "serif", "mono" }, label = "Font" })!.Value;
        var read = System.Text.Json.JsonSerializer.Deserialize<PickerParameters>(sent, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        read.Values.ShouldBe(["serif", "mono"]);
        read.Selected.ShouldBe(["serif"]);
    }

    [Fact]
    public void The_hosts_color_and_font_pickers_are_fallbacks_a_module_replaces()
    {
        ModuleDialogInfo[] host =
        [
            new("platform/pick-color", "Choose a color", [PickerCapabilities.Color]),
            new("platform/pick-font", "Choose a font", [PickerCapabilities.Font])
        ];
        DialogProviders.Order(PickerCapabilities.Color, [], host, null).ShouldHaveSingleItem().Id.ShouldBe("platform/pick-color");
        DialogProviders.Order(PickerCapabilities.Font, [], host, null).ShouldHaveSingleItem().Id.ShouldBe("platform/pick-font");
        DialogProviders.Order(PickerCapabilities.Color, [new ModuleDialogInfo("Module.Brand/pick-color", null, [PickerCapabilities.Color])], host, null)
            .Select(d => d.Id).ShouldBe(["Module.Brand/pick-color", "platform/pick-color"]);
    }

    [Fact]
    public void A_picker_offers_only_known_tokens_in_the_callers_order()
    {
        ThemeTokens.Offered(ThemeTokens.Colors, ["accent", "#ff0000", "primary", "accent"]).ShouldBe(["accent", "primary"]);
        ThemeTokens.Offered(ThemeTokens.Colors, null).ShouldBe(ThemeTokens.Colors);
        ThemeTokens.Offered(ThemeTokens.Fonts, ["comic-sans"]).ShouldBe(ThemeTokens.Fonts);
        ThemeTokens.ColorCss("brand-1").ShouldBe("var(--mb-color-brand-1)");
        ThemeTokens.NameOf("mono").ShouldBe("Monospace");
    }
}
