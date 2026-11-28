---
title: Windows and diffs
description: MudTail's window manager (non-modal windows, a taskbar, keyboard and RTL) and the Monaco diff editor, in JavaScript and in Blazor.
sidebar:
  order: 12
---

The platform is growing into a virtual desktop: a module can open like an app, in a window beside the page and beside
other windows. MudTail provides the windows and a diff editor for comparing two versions of a text; Blazor modules use
both through `IModuleDialogs` and `MudTailDiffEditor`.

## Windows

A window is **non-modal**: the page and every other window stay usable while it is open. The user drags it by its
title bar, resizes it from any edge or corner, minimises it to the taskbar, maximises and restores it (the bar's button,
or a double-click on the bar). A click anywhere in a window brings it to the front. `MudDialog` stays MudTail's modal
dialog and is unchanged.

```js
import { openWindow, getWindowManager } from 'mudtail';

const win = openWindow({
  title: 'Notes',
  content: element,                 // an element, HTML, or { getElement(), dispose() }
  width: 640, height: 480,          // px or a CSS length: '60vw', '70vh', '50%'
  onClose: () => save(),            // return false to keep it open
  onStateChange: (state) => …,      // 'normal' | 'minimized' | 'maximized'
});
win.minimize(); win.restore(); win.maximize(); win.focus(); win.close();

getWindowManager().list();           // back to front
getWindowManager().setTaskbar(slot); // the taskbar in the layout (default: floating at the bottom of the page)
```

Windows sit above the app bar and drawers and always below modal dialogs, popovers, tooltips and toasts
(`--mud-zindex-window`, 1250–1299). Without x / y, new windows cascade from the inline-start corner.

### From Blazor

A module dialog opens as a window when the caller asks:

```csharp
await Dialogs.ShowAsync("Module.DynamicFields/preview", parameters,
    new DialogOptions { Window = new WindowOptions { Width = "900px" } });
```

See [Dialogs between client modules](/guides/module-dialogs/#open-it-as-a-window). The host renders the frame and
hands it to `attachWindow(frame, options, dotNetRef)` in MudTail's runtime, which adds the behaviour without touching the
frame's children. A layout that wants the taskbar in its own footer calls `setWindowTaskbar(element)` on the runtime.

### Keyboard

| Keys | What they do |
| --- | --- |
| Tab | Moves through the window and on to the page: windows never trap the focus (modal dialogs keep Tab inside) |
| Arrow keys, on the title bar | Move the window 10 px (with Ctrl, 50 px) |
| Shift + arrow keys, on the title bar | Resize it from the bottom corner opposite the title's start |
| Enter or Space, on the title bar | Maximise or restore |
| Escape | Puts a keyboard move back; closes the window only with `closeOnEscape` (its content keeps Escape) |
| Alt + F6 | The next window |
| Taskbar: ← → Home End, Enter | Between buttons; Enter restores a window, or minimises the active one |

### Screen readers, contrast and RTL

- A window is `role="dialog"` with `aria-modal="false"`, named by its title. The title bar is focusable and its
  description lists the keys above. Minimise, maximise and restore are announced in a polite live region.
- The taskbar is a `role="toolbar"`; each button has `aria-pressed` for the active window. A minimised window's button
  is dashed as well as muted, so the state is not told by colour alone.
- Colours are MudTail's palette tokens only, so the dark theme needs nothing more. Measured in the demo: the title is
  13:1 (light) and 16:1 (dark) against the bar, the icon buttons 4.2:1 and 6.5:1.
- In Arabic the title bar's buttons sit on the left, windows cascade from the right, open windows mirror when the
  direction changes, and Shift + Left grows a window leftwards. Arrow keys stay physical (Left moves left).
- Animations are off with `prefers-reduced-motion`.

## Diffs

`MudMonacoDiff` is Monaco's diff editor, side by side or inline, loaded on demand with the code editor (the same chunk,
self-hosted workers, the MudTail theme).

```js
const diff = new MudMonacoDiff({
  original: v3, modified: v4, language: 'json',
  originalLabel: 'Version 3', modifiedLabel: 'Version 4',
  inline: false,                    // true: one column
  readOnly: true,                   // false: the modified side can be edited (onChange)
  onDiff: (changes) => …,           // [{ originalStart, originalEnd, modifiedStart, modifiedEnd }]
});
host.appendChild(diff.getElement());
diff.setInline(true); diff.next(); diff.setTexts(a, b);
```

In Blazor:

```razor
<MudTailDiffEditor Original="@v3" Modified="@v4" Language="json"
                   OriginalLabel="@L["Version 3"]" ModifiedLabel="@L["Version 4"]" Height="420px" />
```

The toolbar switches between side by side and inline, jumps to the previous and next change and counts them; inside the
editor, F7 and Shift+F7 open Monaco's accessible diff viewer, which reads each change line by line. Until Monaco loads,
and when it can't, a plain unified diff shows (`+` and `-` marks as well as colours).

:::caution[Right-to-left text]
Monaco has limited right-to-left support: it has no bidirectional caret or selection, and Arabic text in it is shown but
not edited comfortably. The diff panes are therefore always left-to-right, in Arabic pages too; the toolbar around them
is localised and mirrors. Use the diff for JSON and raw text. A diff of content people read (a revision's title and
body) belongs in a structured, localised view of its own, with this diff as its "Raw" tab.
:::
