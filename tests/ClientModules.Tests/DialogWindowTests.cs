using soft.square.net.ModularBlazor.Abstractions;

namespace soft.square.net.ClientModules.Tests;

/// <summary>
/// "Open as a window" is opt-in (DialogOptions.Resolve, what the host shows a dialog with): every existing call stays a
/// modal dialog with the defaults it had before.
/// </summary>
public sealed class DialogWindowTests
{
    [Fact]
    public void Without_options_a_dialog_stays_modal_with_the_old_defaults()
    {
        var resolved = DialogOptions.Resolve(null, new ClientDialogAttribute("Module.Shifts/pick-shift") { Title = "Pick a shift" });

        resolved.Window.ShouldBeNull();
        resolved.Title.ShouldBe("Pick a shift");
        resolved.MaxWidth.ShouldBe("520px");
        resolved.CloseOnOverlayClick.ShouldBe(true);
        resolved.CloseOnEscape.ShouldBe(true);
    }

    [Fact]
    public void Existing_options_keep_their_meaning()
    {
        var resolved = DialogOptions.Resolve(
            new DialogOptions { Title = "Mine", MaxWidth = "90vw", CloseOnEscape = false, CloseOnOverlayClick = false },
            new ClientDialogAttribute("Module.Shifts/pick-shift") { Title = "Pick a shift", MaxWidth = "600px" });

        resolved.Window.ShouldBeNull();
        resolved.Title.ShouldBe("Mine");
        resolved.MaxWidth.ShouldBe("90vw");
        resolved.CloseOnEscape.ShouldBe(false);
        resolved.CloseOnOverlayClick.ShouldBe(false);
    }

    [Fact]
    public void A_caller_asks_for_a_window()
    {
        var resolved = DialogOptions.Resolve(
            new DialogOptions { Window = new WindowOptions { Width = "900px", Maximized = true } },
            new ClientDialogAttribute("Module.DynamicFields/preview"));

        resolved.Window.ShouldNotBeNull();
        resolved.Window.Width.ShouldBe("900px");
        resolved.Window.Height.ShouldBe("480px");
        resolved.Window.Maximized.ShouldBeTrue();
        resolved.Window.Resizable.ShouldBeTrue();
        resolved.Window.StayOpenOnNavigation.ShouldBeFalse();
        // Escape belongs to the window's content unless the caller says otherwise.
        resolved.CloseOnEscape.ShouldBe(false);
    }

    [Fact]
    public void A_window_closes_on_Escape_when_the_caller_says_so()
    {
        var resolved = DialogOptions.Resolve(new DialogOptions { Window = new(), CloseOnEscape = true }, null);
        resolved.CloseOnEscape.ShouldBe(true);
    }

    [Fact]
    public void A_dialog_that_prefers_a_window_gets_one_with_its_own_size()
    {
        var info = new ClientDialogAttribute("Module.Storage/file-browser") { Window = true, WindowWidth = "960px", WindowHeight = "70vh" };

        var resolved = DialogOptions.Resolve(null, info);

        resolved.Window.ShouldNotBeNull();
        resolved.Window.Width.ShouldBe("960px");
        resolved.Window.Height.ShouldBe("70vh");

        // The caller's size wins over the dialog's.
        DialogOptions.Resolve(new DialogOptions { Window = new() { Width = "500px" } }, info).Window!.Width.ShouldBe("500px");
    }

    [Fact]
    public void A_caller_can_still_ask_for_a_modal_dialog()
    {
        var info = new ClientDialogAttribute("Module.Storage/file-browser") { Window = true };

        var resolved = DialogOptions.Resolve(new DialogOptions { Window = WindowOptions.Modal }, info);

        resolved.Window.ShouldBeNull();
        resolved.CloseOnEscape.ShouldBe(true);
    }

    [Fact]
    public void Options_without_a_window_do_not_override_the_dialogs_preference()
    {
        var info = new ClientDialogAttribute("Module.Storage/file-browser") { Window = true };
        DialogOptions.Resolve(new DialogOptions { Title = "Files" }, info).Window.ShouldNotBeNull();
    }
}
