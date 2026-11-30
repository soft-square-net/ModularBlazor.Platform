using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Share.All;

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
    public void A_user_picker_takes_a_unit_and_returns_the_email_as_detail()
    {
        DialogResult.ToJson(new PickerParameters(Multiple: false, Selected: ["u1"], UnitId: "unit-7"))!.Value.GetProperty("unitId").GetString()
            .ShouldBe("unit-7");

        var result = DialogResult.Ok(new { ids = new[] { "u1" }, items = new[] { new { id = "u1", text = "Mona Ali", detail = "mona@acme.test" } } })
            .As<PickerResult>()!;
        result.Items.ShouldHaveSingleItem().ShouldBe(new PickedItem("u1", "Mona Ali", Detail: "mona@acme.test"));
    }
}
