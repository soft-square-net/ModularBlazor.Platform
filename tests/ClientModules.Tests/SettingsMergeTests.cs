using soft.square.net.WebApi.Modules.Core.ClientModules;

namespace soft.square.net.ClientModules.Tests;

/// <summary>What a module's code declares reaches an installed record; what an admin edited stays.</summary>
public sealed class SettingsMergeTests
{
    private static ClientModuleSettings Settings(string? layout = null, string[]? styles = null, string[]? prefixes = null, string[]? deps = null) => new()
    {
        Layout = layout, Styles = styles ?? [], RoutePrefixes = prefixes ?? [], Dependencies = deps ?? []
    };

    [Fact]
    public void A_setting_the_admin_did_not_edit_follows_the_code()
    {
        var old = Settings("old-layout", ["a.css"], ["news"]);
        var merged = ClientModuleSettingsMerge.Merge(old, old, Settings("new-layout", ["a.css", "b.css"], ["news", "sport"]));

        merged.Layout.ShouldBe("new-layout");
        merged.Styles.ShouldBe(["a.css", "b.css"]);
        merged.RoutePrefixes.ShouldBe(["news", "sport"]);
    }

    [Fact]
    public void An_edited_single_setting_stays_and_lists_keep_the_admins_entries()
    {
        var old = Settings("old-layout", ["a.css"], ["news"]);
        var admin = Settings("admin-layout", ["a.css", "mine.css"], ["news"]);
        var merged = ClientModuleSettingsMerge.Merge(admin, old, Settings("new-layout", ["a.css", "b.css"], ["news"]));

        merged.Layout.ShouldBe("admin-layout");
        merged.Styles.ShouldBe(["a.css", "mine.css", "b.css"]); // the admin's own entry stays, the code's new one is added
    }

    [Fact]
    public void An_entry_the_code_dropped_is_removed_unless_it_was_never_the_codes()
    {
        var old = Settings(styles: ["a.css", "gone.css"]);
        var admin = Settings(styles: ["a.css", "gone.css", "mine.css"]);

        ClientModuleSettingsMerge.Merge(admin, old, Settings(styles: ["a.css"])).Styles.ShouldBe(["a.css", "mine.css"]);
    }

    [Fact]
    public void An_entry_the_admin_removed_does_not_come_back_while_the_code_still_declares_it()
    {
        var old = Settings(styles: ["a.css", "b.css"]);
        var admin = Settings(styles: ["a.css"]);

        ClientModuleSettingsMerge.Merge(admin, old, Settings(styles: ["a.css", "b.css"])).Styles.ShouldBe(["a.css"]);
    }

    [Fact]
    public void Without_a_baseline_single_settings_stay_and_lists_only_gain()
    {
        var admin = Settings("admin-layout", ["mine.css"], ["mine"], ["x"]);
        var merged = ClientModuleSettingsMerge.Merge(admin, previous: null, Settings("code-layout", ["a.css"], ["news"], ["x", "UI.MudTail"]));

        merged.Layout.ShouldBe("admin-layout");
        merged.Styles.ShouldBe(["mine.css", "a.css"]);
        merged.RoutePrefixes.ShouldBe(["mine", "news"]);
        merged.Dependencies.ShouldBe(["x", "UI.MudTail"]);
    }
}
