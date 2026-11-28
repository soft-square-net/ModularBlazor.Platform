# MudTail: MudDock, the IDE-Style Docking Layout

> Standalone knowledge file for `MudDock` (`src/dock/`): a Visual Studio-style docking layout with tab groups, recursive splits, drag-and-drop docking, splitters, maximize, auto-hide edge strips with flyouts, and layout persistence. It is used by the demo's IDE page and exposed to Blazor through `create("dock", …)`, with panel bodies rendered as **Blazor root components**.

## 1. Architectural decisions and business logic

- **It is a port of VsDock** (the "Blazor WASM Web IDE Dock Panel Layout" project's `DockService`) to vanilla JS, themed with MudTail tokens.
- **Model and view are split:**
  - `src/dock/model.js` (`DockModel`) holds the tree. It is pure logic, tested in Node by `model.test.js`.
  - `src/dock/MudDock.js` is the DOM view.
  - The model raises `change` after every mutation.
- **The tree:** splits (`direction`, `children`, `weight`) hold groups or other splits. Groups hold panels (`activePanelId`, `tabsAtBottom`, `weight`). A panel has `id`, `key`, `title` and `state`. Auto-hidden groups live on a side strip (`sideOf`).
- **Panel definitions:** `{ key, title, icon, allowMultiple?, document?, render(panel, ctx) }`.
  - `render` returns a Node, a string, or `{ element, dispose }`.
  - `ctx.setState(name, value)` stores a string in `panel.state`. The state is saved with the layout and kept when the panel moves.
- **Keyed rendering is the core decision.** Every split, group and panel element is created **once** and cached by id. Each change only **moves** the nodes whose place changed (`syncChildren`), so panel content (text, scroll position, focus, a running Blazor component) is never rebuilt.
  - The first version rebuilt the dock from HTML strings on every change. That lost editor text and focus.
- **Drag and drop, two input paths:**
  - **Mouse:** native HTML5 DnD on tabs and group headers.
  - **Touch and pen:** pointer-event dragging that starts after **8px** of movement, so taps and scrolling still work.
- **Drop targets:**
  - **Edge band of the workspace:** 18px, or 6px on top so it doesn't steal drops meant for the tab strip. Dropping there docks around everything.
  - **A block's edge:** 30% of the block's size, for a split drop.
  - **The centre:** adds the panel as a tab.
  - **The tab strip:** inserts at a position.
  - Drop zones: `DropZone.Center | Left | Right | Top | Bottom`.
- **RTL:** start and end follow `isRtl()`, so the layout mirrors. **Code never flips:** editor panes keep `dir="ltr"`.
- **Texts** go through `t('dock.*')`, so menus and tooltips are translated (`src/locales/ar.js`).
- **Persistence:**
  - `storageKey` saves to `localStorage`.
  - `serialize()` / `load(json)` work in both directions.
  - `DockModel.layoutFrom(object | string)` turns a saved or hand-written layout into a default layout.
  - The demo uses a **per-locale storage key**, so switching language doesn't restore panel titles in the other language.

## 2. Working code

### JavaScript

```js
import { MudDock, DockModel, DropZone } from 'mudtail';

const dock = new MudDock({
  definitions: [
    { key: 'explorer', title: 'Explorer', icon: 'folder', render: (panel) => explorerTree() },
    { key: 'editor', title: 'Editor', document: true, allowMultiple: true,
      render: (panel, ctx) => { const ta = document.createElement('textarea'); ta.dir = 'ltr';
        ta.value = panel.state.text ?? ''; ta.oninput = () => ctx.setState('text', ta.value); return ta; } },
    { key: 'output', title: 'Output', render: () => '<pre class="ide-log"></pre>' },
  ],
  defaultLayout: null,            // or DockModel.layoutFrom(savedJson)
  blockKey: 'note',               // panel kind used by "add a block"
  storageKey: 'my-app.layout',    // save / restore
});
container.appendChild(dock.getElement());

const m = dock.model;
m.on('change', () => console.log(m.serialize()));
m.addPanel('output', m.groups[0].id, DropZone.Bottom);
m.openDocument('editor', 'Program.cs', { text: '…' });
// activate(groupId, panelId), close(panelId), closeGroup, resize(splitId, weights), toggleTabsPosition(groupId),
// toggleMaximize(groupId), restore(), resetLayout(), autoHide(groupId), pin(groupId), setFlyoutWidth(groupId, px),
// moveTo(sourceType, sourceId, targetId, zone, index), serialize(), load(json)
dock.clearSaved(); dock.dispose();
```

### Blazor: panels are Blazor components

```csharp
// Program.cs: register every panel component for JavaScript
builder.RootComponents.RegisterForJavaScript<ExplorerPanel>("app-explorer");
builder.RootComponents.RegisterForJavaScript<EditorPanel>("app-editor");

// ExplorerPanel.razor receives:
[Parameter] public string PanelId { get; set; } = "";
[Parameter] public string PanelKey { get; set; } = "";
[Parameter] public string Title { get; set; } = "";

// The page
_dock = await mud.InvokeAsync<IJSObjectReference>("create", "dock", host, new {
    storageKey = "admin.ide",
    definitions = new object[] {
        new { key = "explorer", title = "Explorer", icon = "folder", component = "app-explorer" },
        new { key = "editor", title = "Editor", document = true, allowMultiple = true, component = "app-editor" },
    },
}, DotNetObjectReference.Create(this));
// OnMudEvent("layout", json) after every change → store it per user
```

- **Handle methods:** `addPanel(key, groupId?, zone = 'Center')`, `show(key)`, `openDocument(key, title, state)` (returns the panel id), `close(panelId)`, `activate(panelId)`, `getPanelState(panelId)`, `setPanelState(panelId, name, value)`, `resetLayout()`, `clearSaved()`, `serialize()`, `load(json)`, `dispose()`.
- **How a panel is mounted** (from `src/blazor.js`): each panel body is `blazor.rootComponents.add(element, component, { panelId, panelKey, title })`.
  - Blazor owns that DOM, and the dock only ever moves the wrapper element.
  - If the panel closes before `add` resolves, the component is disposed as soon as it arrives.
  - If root components aren't available, the panel shows a message instead of throwing.

## 3. Bugs fixed and edge cases to avoid

- **The first version rebuilt everything from strings** on every change, which lost editor content, scroll and focus. It was replaced with keyed rendering and `syncChildren`.
- **Code flipped in RTL.** Editors and logs keep `dir="ltr"`; only the chrome mirrors.
- **Stale or duplicated panels after a reload:** layouts saved under one language came back with titles in that language. Fixed with a per-locale storage key in the demo. Titles come from the definitions, not from the saved JSON.
- **Touch dragging** needs the 8px threshold, or tapping a tab starts a drag.
- **Blazor root components must be registered** (`RegisterForJavaScript`) before the dock is created. Otherwise the panel shows "Blazor root components are not available".
- **Panel state values are strings** (`setPanelState` calls `String(value)`). Serialise complex state yourself.

## 4. Pending tasks and next steps

- [ ] **No real Blazor page uses the dock yet.** Try `create("dock")` with real `RegisterForJavaScript` panels in the admin app, and store the `layout` event per user through the API.
- [ ] Do a manual touch test of tab dragging on a phone or tablet.
- [ ] Optional: keyboard docking (move a panel to a zone without a pointer).
