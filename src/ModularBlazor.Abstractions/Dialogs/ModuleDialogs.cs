using System.Text.Json;
using soft.square.net.Share.All;

namespace soft.square.net.ModularBlazor.Abstractions;

/// <summary>
/// Opens a dialog that a client module provides, from any module, without a reference to it, and waits for its result.
/// <para>
/// A dialog is addressed by its id, <c>"{module id}/{name}"</c> (e.g. <c>"Module.Shifts/pick-shift"</c>): the host
/// loads the owning module on first use (as it does for a page of it), shows the dialog in MudTail's dialog shell and
/// completes the task when the dialog closes. Parameters and the result travel as JSON, so the caller and the dialog
/// share no types: the id and the two JSON shapes are the dialog's contract, versioned like an HTTP route.
/// </para>
/// <code>
/// var result = await Dialogs.ShowAsync("Module.Shifts/pick-shift", new { sectionId = 3 });
/// if (!result.Canceled) { var picked = result.As&lt;PickedShift&gt;(); ... }
/// </code>
/// </summary>
public interface IModuleDialogs
{
    /// <summary>
    /// Shows the dialog and completes when it closes: with its data when it called <see cref="IDialogReference.Close"/>,
    /// canceled when it was dismissed (its ✕, Escape, the overlay, <see cref="IDialogReference.Cancel"/>, navigation away
    /// from the page, or <paramref name="cancellationToken"/>). With <see cref="DialogOptions.Window"/> it opens as a
    /// non-modal window instead and completes the same way when the window closes.
    /// </summary>
    /// <exception cref="ModuleDialogException">
    /// No module in the user's catalog provides <paramref name="dialogId"/>, or its module could not be loaded.
    /// </exception>
    Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Whether a module in the signed-in user's catalog may provide this dialog (its module is not loaded for this).</summary>
    bool IsAvailable(string dialogId);

    /// <summary>
    /// The dialogs in the signed-in user's catalog that provide a capability (<see cref="ClientDialogAttribute.Provides"/>,
    /// e.g. <see cref="PickerCapabilities.Asset"/>), in module id order, followed by the host's own dialogs that provide it
    /// (a fallback any module replaces by providing the capability). A dialog with
    /// <see cref="ClientDialogAttribute.Permissions"/> the user holds none of is left out. Read from the catalog: no
    /// module is loaded, and each title is already in the user's language (from the module's i18n files).
    /// </summary>
    IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) => [];

    /// <summary>
    /// The id of a dialog that provides <paramref name="capability"/> (the first of <see cref="FindProviders"/>), or null
    /// when no module in the user's catalog provides it. Pass the id to <see cref="ShowAsync"/>:
    /// <c>if (Dialogs.FindProvider(PickerCapabilities.Asset) is { } id) await Dialogs.ShowAsync(id, ...)</c>.
    /// </summary>
    string? FindProvider(string capability) => FindProviders(capability).FirstOrDefault()?.Id;
}

/// <summary>How the host shows a dialog. Unset values come from the dialog's <see cref="ClientDialogAttribute"/>.</summary>
/// <remarks>
/// A dialog is modal unless the caller asks for a window (<see cref="Window"/>), or the dialog's attribute says it is
/// best shown as one (<see cref="ClientDialogAttribute.Window"/>) and the caller did not say otherwise.
/// </remarks>
public sealed record DialogOptions
{
    /// <summary>The title bar's text.</summary>
    public string? Title { get; init; }

    /// <summary>A CSS length, e.g. "520px" (the default) or "90vw".</summary>
    public string? MaxWidth { get; init; }

    /// <summary>Whether clicking outside the dialog cancels it. Default true.</summary>
    public bool? CloseOnOverlayClick { get; init; }

    /// <summary>
    /// Whether Escape cancels it. Default true for a dialog; for a window, false unless set here (Escape belongs to the
    /// window's content: an editor, a menu).
    /// </summary>
    public bool? CloseOnEscape { get; init; }

    /// <summary>
    /// Set to show the dialog as a non-modal MudTail window: it can be moved, resized, minimised to the taskbar and
    /// maximised, several can be open at once, and the page stays usable. Null (the default) keeps the dialog's own
    /// choice (<see cref="ClientDialogAttribute.Window"/>), which is a modal dialog unless it says otherwise; use
    /// <see cref="WindowOptions.Modal"/> to force a modal dialog. <see cref="IModuleDialogs.ShowAsync"/> still completes
    /// when the window closes; a caller that does not need the result need not await it.
    /// <code>await Dialogs.ShowAsync("Module.DynamicFields/preview", p, new() { Window = new() { Width = "900px" } });</code>
    /// </summary>
    public WindowOptions? Window { get; init; }

    /// <summary>
    /// The options the host shows a dialog with: the caller's, then the dialog's attribute, then the defaults
    /// (520px wide; a dialog closes on Escape and on the overlay; a window 640 × 480, closing on Escape only when asked).
    /// </summary>
    public static DialogOptions Resolve(DialogOptions? caller, ClientDialogAttribute? info)
    {
        var window = caller?.Window switch
        {
            { IsModal: true } => null,
            { } asked => asked,
            null when info?.Window == true => new WindowOptions(),
            _ => null,
        };
        if (window is not null)
        {
            window = window with
            {
                Width = window.Width ?? info?.WindowWidth ?? "640px",
                Height = window.Height ?? info?.WindowHeight ?? "480px",
            };
        }

        return new DialogOptions
        {
            Title = caller?.Title ?? info?.Title,
            MaxWidth = caller?.MaxWidth ?? info?.MaxWidth ?? "520px",
            CloseOnOverlayClick = caller?.CloseOnOverlayClick ?? true,
            CloseOnEscape = caller?.CloseOnEscape ?? window is null,
            Window = window,
        };
    }
}

/// <summary>How a dialog shown as a window (<see cref="DialogOptions.Window"/>) looks and behaves.</summary>
public sealed record WindowOptions
{
    /// <summary>The window's width, a CSS length in px, %, vw or vh ("640px" by default, or the dialog's own).</summary>
    public string? Width { get; init; }

    /// <summary>The window's height ("480px" by default, or the dialog's own).</summary>
    public string? Height { get; init; }

    /// <summary>Whether it can be resized from its edges. Default true.</summary>
    public bool Resizable { get; init; } = true;

    /// <summary>Whether it opens maximised.</summary>
    public bool Maximized { get; init; }

    /// <summary>
    /// Whether it stays open when the user navigates to another page. Default false: like a dialog, navigation cancels
    /// it, since the page that asked for it is gone. Set it for windows that stand on their own (a file browser, an
    /// editor that saves itself); the caller's task still completes when the window closes.
    /// </summary>
    public bool StayOpenOnNavigation { get; init; }

    /// <summary>A modal dialog after all, even when the dialog's attribute prefers a window. See <see cref="Modal"/>.</summary>
    public bool IsModal { get; private init; }

    /// <summary>Pass as <see cref="DialogOptions.Window"/> to show a dialog whose attribute prefers a window as a modal dialog.</summary>
    public static WindowOptions Modal { get; } = new() { IsModal = true };
}

/// <summary>How a dialog ended, and the data it returned.</summary>
public sealed class DialogResult
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private DialogResult(bool canceled, JsonElement? data)
    {
        Canceled = canceled;
        Data = data;
    }

    /// <summary>True when the dialog was dismissed rather than closed with a result.</summary>
    public bool Canceled { get; }

    /// <summary>What the dialog passed to <see cref="IDialogReference.Close"/>, as JSON (null when it passed nothing).</summary>
    public JsonElement? Data { get; }

    /// <summary>The data in the caller's own type (web JSON naming: camelCase, case-insensitive).</summary>
    public T? As<T>() => Data is { } data ? data.Deserialize<T>(Json) : default;

    public static DialogResult Ok(object? data = null) => new(false, ToJson(data));

    public static DialogResult Cancel() => new(true, null);

    /// <summary>A value as web JSON (camelCase), the way dialog parameters and results travel.</summary>
    public static JsonElement? ToJson(object? value) => value switch
    {
        null => null,
        JsonElement element => element.Clone(),
        _ => JsonSerializer.SerializeToElement(value, value.GetType(), Json),
    };
}

/// <summary>
/// Marks a component as a dialog other modules can open by id. The id must start with the module's own id:
/// <c>@attribute [ClientDialog("Module.Shifts/pick-shift", Title = "Pick a shift")]</c>.
/// <para>
/// The host renders the dialog's frame (overlay, title bar with a close button); the component renders its body and
/// its buttons, usually a <c>div.mud-dialog-content</c> and a <c>div.mud-dialog-actions</c>, and closes itself through
/// the cascading <see cref="IDialogReference"/>.
/// </para>
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ClientDialogAttribute(string id) : Attribute
{
    public string Id { get; } = id;

    /// <summary>Default title bar text (the caller's <see cref="DialogOptions.Title"/> wins).</summary>
    public string? Title { get; set; }

    /// <summary>Default maximum width, a CSS length.</summary>
    public string? MaxWidth { get; set; }

    /// <summary>
    /// Whether the dialog is best shown as a non-modal window (a preview, a file browser, an editor): callers that pass
    /// no <see cref="DialogOptions.Window"/> get one. Default false: a modal dialog.
    /// </summary>
    public bool Window { get; set; }

    /// <summary>The window's default width when shown as one, a CSS length (e.g. "900px").</summary>
    public string? WindowWidth { get; set; }

    /// <summary>The window's default height when shown as one, a CSS length (e.g. "70vh").</summary>
    public string? WindowHeight { get; set; }

    /// <summary>
    /// What the dialog provides, so callers find it by capability rather than by id
    /// (<see cref="IModuleDialogs.FindProvider"/>): "{kind}:{name}" in lower case, e.g. <c>Provides = new[] { "picker:asset" }</c>.
    /// A dialog that provides a <see cref="PickerCapabilities">picker</see> takes <see cref="PickerParameters"/> and
    /// closes with a <see cref="PickerResult"/>. Read from the module's metadata when it is uploaded.
    /// </summary>
    public string[] Provides { get; set; } = [];

    /// <summary>
    /// The user needs any one of these permissions to be offered the dialog by capability
    /// (<see cref="IModuleDialogs.FindProviders"/>): a richer picker that needs a module's read permission
    /// (<c>Permissions = new[] { "org.read" }</c>) then gives way to the next provider for users who lack it. Empty: no
    /// condition. It only chooses the provider; the dialog's API still decides what the person may see.
    /// </summary>
    public string[] Permissions { get; set; } = [];
}

/// <summary>
/// Given to an open dialog component as a cascading parameter:
/// <c>[CascadingParameter] public IDialogReference Dialog { get; set; } = default!;</c>
/// </summary>
public interface IDialogReference
{
    /// <summary>The dialog's id.</summary>
    string Id { get; }

    /// <summary>What the caller passed as parameters, as JSON (null when it passed none).</summary>
    JsonElement? Parameters { get; }

    /// <summary>The parameters in the dialog's own type (web JSON naming), or default when there are none.</summary>
    T? GetParameters<T>();

    /// <summary>Closes the dialog with a result; the caller's <see cref="IModuleDialogs.ShowAsync"/> gets it as JSON.</summary>
    void Close(object? data = null);

    /// <summary>Closes the dialog without a result.</summary>
    void Cancel();
}

/// <summary>A dialog could not be shown: unknown id, a module the user may not use, or a module that failed to load.</summary>
public sealed class ModuleDialogException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Dialog ids: <c>"{module id}/{name}"</c>.</summary>
public static class DialogIds
{
    /// <summary>The module id part of a dialog id, or null when the id has no "/".</summary>
    public static string? ModuleOf(string dialogId)
    {
        var slash = dialogId.IndexOf('/');
        return slash > 0 && slash < dialogId.Length - 1 ? dialogId[..slash] : null;
    }
}
