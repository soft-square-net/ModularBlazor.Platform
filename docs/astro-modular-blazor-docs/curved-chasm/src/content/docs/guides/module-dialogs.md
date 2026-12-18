---
title: Dialogs between client modules
description: One client module opens a dialog that another provides, by id, and awaits its result, with no reference between them (IModuleDialogs).
sidebar:
  order: 7
---

Client modules are built and installed separately, so one never references another. A module can still open a
dialog that another module provides: it asks the host by **dialog id**. The host loads the owning module, shows the
dialog in MudTail's dialog frame and returns the result to the caller.

```mermaid
sequenceDiagram
    participant A as Module A (a page)
    participant H as Host (BlzWebClient)
    participant B as Module B
    A->>H: ShowAsync("Module.Shifts/pick-shift", { unitId })
    H->>H: Module.Shifts in the user's catalog?
    H->>B: EnsureLoadedAsync (download on first use, dependencies first)
    H->>H: keep B's styles and scripts on the page
    H->>B: render the [ClientDialog] component in the dialog frame
    B-->>H: Dialog.Close({ shiftId, ... }) or Cancel
    H-->>A: DialogResult (JSON)
```

Everything runs in the browser, in one .NET runtime: there is no server round trip, broker or SignalR hub. When the
server or another user needs to ask a user something, deliver that event to the client (SignalR) and show the dialog
through the same service.

## Provide a dialog (module B)

Put `[ClientDialog]` on a component. Its id is `"{module id}/{name}"` and must start with the module's own catalog id
(the host ignores, with a console message, an id under another module's id).

```razor title="Module.Shifts/Dialogs/PickShiftDialog.razor"
@attribute [ClientDialog("Module.Shifts/pick-shift", Title = "Pick a shift")]

@*
  Contract, for other modules:
    parameters  { unitId?: string }
    result      { shiftId, unit, startsAt }
*@

<div class="mud-dialog-content">
  …the module's own UI, calling its own API…
</div>
<div class="mud-dialog-actions">
  <button type="button" class="mud-button-root mud-button-text mud-button-medium" @onclick="Dialog.Cancel">Cancel</button>
  <button type="button" class="mud-button-root mud-button-filled mud-button-primary mud-button-medium"
          @onclick="() => Dialog.Close(new { shiftId = _id, unit = _unit, startsAt = _startsAt })">Choose</button>
</div>

@code {
  [CascadingParameter] public IDialogReference Dialog { get; set; } = default!;

  private sealed record Parameters(Guid? UnitId);

  protected override async Task OnAfterRenderAsync(bool firstRender)
  {
    if (!firstRender) return;
    var unitId = Dialog.GetParameters<Parameters>()?.UnitId;
    …
  }
}
```

The host draws the frame: overlay, title bar, close button. The component draws the body and its buttons, usually a
`div.mud-dialog-content` and a `div.mud-dialog-actions`, and ends the dialog through the cascading
`IDialogReference`:

| Member | What it does |
| --- | --- |
| `Close(object? data)` | Closes the dialog with a result; the caller receives `data` as JSON |
| `Cancel()` | Closes it without a result |
| `GetParameters<T>()` | The caller's parameters in the dialog's own type |
| `Parameters` | The same, as a `JsonElement` |

The dialog is an ordinary component of its module: it injects services (`IHttpClientFactory`, `MudTailRuntime`, ...)
and uses the module's own styles, which stay on the page while the dialog is open, whichever page opened it.

## Open a dialog (module A)

Inject `IModuleDialogs` and await the result. Module A declares no dependency on module B and references none of its
types; it reads the result into a record of its own.

```razor
@inject IModuleDialogs Dialogs

@code {
  private sealed record PickedShift(int ShiftId, string Unit, DateTimeOffset StartsAt);

  private async Task PickAsync()
  {
    var result = await Dialogs.ShowAsync("Module.Shifts/pick-shift", new { unitId = sportsDeskId },
        new DialogOptions { Title = "Pick a sports shift" });
    if (result.Canceled) return;
    var picked = result.As<PickedShift>();
  }
}
```

| | |
| --- | --- |
| `ShowAsync(id, parameters?, options?, cancellationToken?)` | Completes when the dialog closes. Parameters and the result travel as web JSON (camelCase, case-insensitive) |
| `DialogResult.Canceled` | True after ✕, Escape, an overlay click, `Cancel()`, a navigation away from the page, or the cancellation token |
| `DialogResult.As<T>()` / `Data` | The result in the caller's type, or as a `JsonElement` |
| `DialogOptions` | `Title`, `MaxWidth` (a CSS length), `CloseOnOverlayClick`, `CloseOnEscape`; unset values come from `[ClientDialog]` |
| `IsAvailable(id)` | Whether the owning module is in the user's catalog (and lists that dialog), to hide a button that cannot work. Nothing is downloaded |
| `FindProvider(capability)` / `FindProviders(capability)` | The dialog(s) that provide a capability, read from the catalog ([below](#find-a-dialog-by-capability)) |
| `ModuleDialogException` | Unknown id, a module the user may not use, a module that failed to load, or a module without that dialog |

A dialog may open another one: they stack, the newest on top, and only the top one takes clicks.

## Open it as a window

A dialog is modal unless the caller asks for a **window**: a non-modal MudTail window the user can drag, resize,
minimise to the taskbar and maximise, while the page and any other windows stay usable. It is opt-in, so every
existing call still shows a modal dialog.

```razor
@code {
  // A preview beside the form: the caller keeps working while it is open.
  private Task PreviewAsync() => Dialogs.ShowAsync("Module.DynamicFields/preview", new { kind = "post.news" },
      new DialogOptions { Window = new WindowOptions { Width = "900px", Height = "70vh" } });

  // Not awaited: the window lives on its own, and survives navigation.
  private void OpenFiles() => _ = Dialogs.ShowAsync("Module.Storage/file-browser", null,
      new() { Window = new() { StayOpenOnNavigation = true } });
}
```

| | |
| --- | --- |
| `DialogOptions.Window` | A `WindowOptions` shows a window; null (the default) keeps the dialog's own choice: modal, unless its `[ClientDialog(Window = true)]` prefers a window |
| `WindowOptions.Width` / `Height` | CSS lengths in px, %, vw or vh (default `640px` × `480px`, or the dialog's `WindowWidth` / `WindowHeight`) |
| `WindowOptions.Resizable` / `Maximized` | Default true / false |
| `WindowOptions.StayOpenOnNavigation` | Default false: navigation cancels it, as for a dialog. Set it for a window that stands on its own |
| `WindowOptions.Modal` | Forces a modal dialog when the dialog's attribute prefers a window |
| `CloseOnEscape` | For a window, false unless set: Escape belongs to its content (an editor, a menu) |

`ShowAsync` still completes when the window closes, with the result or canceled, so the same dialog component works
both ways: it renders `mud-dialog-content` and `mud-dialog-actions`, which fill the window's body. A dialog that is best
shown as a window says so: `[ClientDialog("Module.Storage/file-browser", Window = true, WindowWidth = "960px")]`.

Many windows may be open at once, each in the taskbar; a modal dialog still opens above all of them. Windows never trap
the focus; modal dialogs keep Tab inside. The keyboard, the screen reader roles and the RTL behaviour are MudTail's
([Windows and diffs](/guides/mudtail-windows/)).

## Find a dialog by capability

Some callers don't care which module provides a dialog, only what it does: "let the user pick an image" works with
whichever module stores files. Such a dialog says what it provides with `Provides`, and the caller asks for the
capability, not the id:

```razor
@attribute [ClientDialog("Module.Storage/pick-asset", Title = "Pick a file", Provides = new[] { PickerCapabilities.Asset })]
```

```csharp
var id = Dialogs.FindProvider(PickerCapabilities.Asset);   // "Module.Storage/pick-asset", or null: hide the button
var picked = await Dialogs.PickAsync(PickerCapabilities.Asset, new PickerParameters(Multiple: true, Accept: "image/*"));
if (picked is not null) Use(picked.Items);                 // null: the user canceled
```

The catalog reads `Provides` from the module's metadata on upload (each value `"{kind}:{name}"` in lower case; others
are dropped with a warning), so `FindProvider` and `FindProviders` (all of them, in module id order) work before the
module is downloaded. A module listed by an older server has no capability list and is found by id only.

Each result's `Title` is in the user's language, so a caller can show it on a button or in a menu as it is. Write the
`[ClientDialog]` title in English and translate it in the module's `i18n/{culture}.json`, with the English text as the
key. The catalog reads those files on upload too: upload a module installed before the platform read them again.

With `Permissions`, a dialog is offered only to users who hold at least one of the listed permissions:

```razor
@attribute [ClientDialog("Module.Organization/pick-person", Provides = new[] { PickerCapabilities.User },
    Permissions = new[] { "org.read" })]
```

`FindProviders` lists the module dialogs the user may use first (in module id order), then the host's own dialogs, so a
host dialog is the fallback. A dialog with `Permissions` is skipped while the user's permissions are not loaded. This
only chooses which dialog opens; the module's API still checks what the dialog reads.

### The picker contract

Every `picker:*` dialog takes the same parameters and closes with the same result, so a caller can use any provider.
`PickerParameters`, `PickerResult` and `PickedItem` (in ModularBlazor.Abstractions) are these shapes in C#:

```json
// parameters
{ "multiple": false, "selected": ["12"], "accept": "image/*", "publicOnly": true, "unitId": "…", "values": ["…"] }
// result
{ "ids": ["12"], "items": [{ "id": "12", "text": "logo.png", "thumbnailUrl": "…", "url": "…", "detail": "…" }] }
```

| Field | Meaning |
| --- | --- |
| `multiple` | The user may pick several items |
| `selected` | Ids already picked, shown as selected |
| `accept` | Assets only: what may be picked, like an HTML `accept` attribute (`"image/*"`, `".pdf,.docx"`) |
| `publicOnly` | Assets only: files with a public URL (for published content) |
| `unitId` | Users only: the organization unit the picker starts in |
| `values` | Colors and fonts only: the theme tokens that may be picked, in order (null: all) |
| `ids` | The picked ids, as text, in the order picked |
| `items` | Enough to show each one without asking its module: `text`, and `thumbnailUrl` / `url` / `detail` (a second line, such as a user's email address) when it has them |

A picker ignores fields that don't apply to it. The standard capabilities are `picker:asset` (Storage),
`picker:keyword`, `picker:term`, `picker:concept` and `picker:user` (`PickerCapabilities`). For `picker:user` the ids
are user ids, and the host provides `platform/pick-user` (see [user names](/backend/user-names/#pick-people-in-a-form)). Any other capability follows the same
`"{kind}:{name}"` form, and the module that defines it documents its shapes.

### Templates

`picker:display` (`PickerCapabilities.Display`) picks a field template (a display) from DynamicFields; pass the field's
key in `values[0]` and the ids are display keys. `picker:post-template` (`PickerCapabilities.PostTemplate`) picks a post
template from the Content Designer; pass the post kind in `values[0]` and the ids are template ids. The Platform only
names the capabilities: each owning module provides the dialog, checks its own permission and documents anything more.

```csharp
var picked = await Dialogs.PickAsync(PickerCapabilities.PostTemplate, new PickerParameters(Values: ["article"]));
```

### Theme colors and fonts

`picker:color` and `picker:font` pick a **theme token**, never a raw value: the ids are tokens from `ThemeTokens.Colors`
(`primary`, `secondary`, `surface`, `text`, `muted`, `accent`, `inverse`, `brand-1`, `brand-2`) or `ThemeTokens.Fonts`
(`body`, `heading`, `serif`, `sans`, `mono`). DynamicFields' typed style values (foreground, background, font) use them.
The host provides `platform/pick-color` and `platform/pick-font`; a module that provides the capability (a brand
palette) is offered first. `values` limits what is offered; tokens the picker doesn't know are left out.

```csharp
var picked = await Dialogs.PickAsync(PickerCapabilities.Color, new PickerParameters(Selected: ["accent"], Values: ["primary", "accent"]));
// picked?.Ids[0] == "primary"
```

MudTail maps each token to a palette variable (`--mb-color-{token}`, with `--mb-color-{token}-contrast` for text on it,
and `--mb-font-{token}`), declared on `:root` and on every `[data-theme]` element, so a token follows the theme and its
dark mode; a site's theme may override them (`--mb-brand-1`, `--mb-brand-2`). The editorial pack writes them as
`data-mb-fg`, `data-mb-bg`, `data-mb-font` and `data-mb-font-size` (with `-sm`..`-xl` per breakpoint).

The pickers' body is `ThemeTokenPicker` (ModularBlazor.Abstractions), usable inline too. **Accessibility**: native radio
buttons in a `fieldset` with a legend (arrow keys move the choice, Tab leaves the group, screen readers read
"Accent, accent, 6 of 9"); swatches and samples are `aria-hidden`; each color shows its swatch in this theme and in dark
mode with a letter in its contrast color; the preview of the choice is a polite live region; every option is a
focus-visible box with logical properties, so it mirrors in RTL; all texts are in Arabic.

## The contract

The dialog id and the two JSON shapes are the contract between the modules, like an HTTP route and its bodies. Write
them down next to the component (as above), keep them backward compatible, and give a changed contract a new id
(`Module.Shifts/pick-shift-v2`) while callers move over. Nothing checks a contract at compile time: test the
call in a playground that installs both modules.

Access follows the catalog. The user's catalog only holds the modules their roles and tenant allow, so a dialog of a
module the user may not use fails with `ModuleDialogException` (check `IsAvailable` first). What the dialog may read or
change is still decided by its module's API, as for its pages.

## How the host does it

- `ModuleManager` registers each loaded module's `[ClientDialog]` components, the way it registers `[LayoutKey]`
  layouts, and drops them when the module is unloaded.
- `ModuleDialogService` (`IModuleDialogs`) checks the catalog, calls `EnsureLoadedAsync` for the owning module (its
  dependencies first, as for a page), and holds the module in `ActiveModuleService` while the dialog is open, so its
  styles and scripts apply on another module's page.
- `Components/ModuleDialogHost.razor`, rendered once in `App.razor` outside the Router, shows the open dialogs in
  MudTail's `mud-dialog-*` frame. Each dialog sits in an `ErrorBoundary`, so a failing dialog shows its error instead of
  breaking the page. Focus moves into a dialog when it opens, and Tab stays inside it (MudTail's `trapFocus`).
- Windows render in the same component, as `section.mud-window` frames with their own title bar (minimise, maximise,
  close) and resize handles. On first render the host calls MudTail's `attachWindow(frame, options)` through
  `MudTailRuntime`: the window manager adds dragging, resizing, the stacking order, the taskbar and the keyboard, and
  sets only inline styles and `data-state` on the frame, so the markup stays Blazor's. Without UI.MudTail a window
  still shows, centred, without dragging.
