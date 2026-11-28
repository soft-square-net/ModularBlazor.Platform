# MudTail: Blazor Interop (`mudtail.blazor.js`) and the Layouts.Default Module Runtime

> Standalone knowledge file for how Blazor WASM modules use MudTail: the interop module `src/blazor.js` (built as `dist/mudtail.blazor.js`), its lifecycle contract, the `create(...)` component table, observers, and how the `Layouts.Default` client module bundles MudTail into `wwwroot/js/module.js` and shares one runtime with every other module through `moduleHost`.

## 1. Architectural decisions and business logic

- **One interop surface.** `src/blazor.js` re-exports the whole public API (`export * from './index.js'`) and adds Blazor-shaped functions. C# works through a single `IJSObjectReference`.
- **The lifecycle contract:**
  - `init(options)` runs once per app.
  - Every `create`, `behavior`, `ripple`, `tooltip`, `lightbox`, `autoInit` and `observe*` call returns a **handle**. C# calls its methods and finally `handle.dispose()` from the component's `DisposeAsync`.
  - Every handle is **tracked** in a `live` Set, and every `dispose()` is idempotent.
  - The module-level `dispose()` disposes everything still alive (module teardown) and returns the count. `activeCount()` is a leak check.
- **Events go to .NET** as `OnMudEvent(string name, payload)` on the `DotNetObjectReference` you pass.
  - A disposed reference must never break the UI, so `invokeMethodAsync(...).catch(() => {})`.
- **Blazor owns its DOM.** Components are appended into a host element that **Blazor renders empty** (`mountInto`). Drawers and dialogs go to `<body>`. Behaviours never add or remove Blazor-rendered children.
- **Things that need the user's token stay in .NET.** The data table raises `query`; the image editor with `saveWith: "dotnet"` raises `save`. .NET calls the API with its authorised `HttpClient` and answers through the handle.
- **`init` is safe as a module entry point.** It only reads `THEME_KEYS = ['primary','secondary','borderRadius','isDark','numerals']` plus `locale`, `persistLocale`, `dir`, `lang` and `autoInit`. moduleHost passing `{ moduleId }` therefore does nothing.
- **Layouts.Default is the runtime host** (`modules/client/Layouts.Default/node-app`, built with Vite into `../wwwroot`):
  - `src/js/module.ts` imports `mudtail/blazor` and **bundles MudTail and GSAP into one self-contained `js/module.js`**, because moduleHost imports it from a blob URL and relative chunks can't load.
  - `init(ctx)` calls `MudTail.init({ autoInit: true })` and returns `{ ...MudTail, moduleId, dispose }`. Other modules get **that object** from `moduleHost.get('Layouts.Default')`, so all modules share one runtime and one set of live handles.
  - On deactivation, `dispose()` disposes every handle created through the shared runtime. Theme variables stay on `<html>`, so the next layout keeps the user's theme.
- **MudTail CSS is unlayered and without preflight in the host** (see file 02). Otherwise plain host rules override MudTail.

## 2. Working code

### Import and init

```csharp
@inject IJSRuntime JS
IJSObjectReference mud =
    await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");          // shared runtime (preferred)
// or a module's own copy:
// await JS.InvokeAsync<IJSObjectReference>("import", "./_content/<Assembly>/js/mudtail.blazor.js");

await mud.InvokeVoidAsync("init", new { primary = "#594ae2", isDark = false, locale = "ar", numerals = "arab", autoInit = true });
```

### `create(name, host, options, dotNetRef)`

| name | What it is / notable events |
| --- | --- |
| `button`, `autocomplete`, `tabs`, `accordion`, `drawer`, `dialog` | Basic components (drawer and dialog ignore `host`) |
| `dock` | IDE layout; panels are Blazor root components; `layout` event (file 08) |
| `datatable` | `query` / `create` / `update` / `delete` / `action` → `setPage`, `failPage`, `completeEdit`, `failEdit` (file 06) |
| `progress`, `progressCircular`, `spinner`, `loading` | Loading and progress (file 05) |
| `tree` | `move`, `change`, `select`, `toggle` |
| `statCard` | Stat hero card (file 04) |
| `imageEditor` | `exported`, `uploaded`, `save`, `error`; `getFile` returns `IJSStreamReference` (file 07) |
| *any plugin component* | Falls back to `buildComponent` from installed plugins (file 10) |

`componentNames()` lists the built-in names and then the plugin names. An unknown name throws with the list of known names.

### Other functions

```text
init(options) → theme              setTheme(updates)        toggleDark()
observeTheme(ref) / observeLocale(ref) / observeDirection(ref)  → handle; OnMudEvent("theme" | "locale" | "direction", …)
toast(message, type)               ripple(el) / tooltip(el, text, position) → handle
autoInit(root) → handle            behavior(name, el) → handle or null   lightbox(items, index)
buttonLoading(el, bool)            pageLoading(true | false | 0–100)
loadPlugin(url, options) / loadPlugins([...]) / plugin(name) / invokePlugin(name, method, ...args) / plugins() / removePlugin(name, force) / observePlugins(ref)
dispose() → count                  activeCount()
```

### Component pattern

```razor
@implements IAsyncDisposable
<div @ref="_host"></div>   @* rendered empty: MudTail fills it *@
@code {
    ElementReference _host; IJSObjectReference? _mud, _tabs; DotNetObjectReference<MyPage>? _ref;
    protected override async Task OnAfterRenderAsync(bool first)
    {
        if (!first) return;
        _mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
        _ref = DotNetObjectReference.Create(this);
        _tabs = await _mud.InvokeAsync<IJSObjectReference>("create", "tabs", _host, new { tabs = … }, _ref);
    }
    [JSInvokable] public Task OnMudEvent(string name, JsonElement payload) { …; return Task.CompletedTask; }
    public async ValueTask DisposeAsync()
    {
        if (_tabs is not null) await _tabs.InvokeVoidAsync("dispose");
        _ref?.Dispose();
    }
}
```

### Layouts.Default build (`node-app/vite.config.ts`, `src/js/module.ts`)

```ts
rollupOptions: {
  input: { module: 'src/js/module.ts', /* + every non-partial src/framework/*.{css,scss} */ },
  // moduleHost calls the entry's exports (default/init, dispose). An app build drops entry exports by
  // default, which tree-shakes module.js down to nothing.
  preserveEntrySignatures: 'exports-only',
  output: { format: 'es', entryFileNames: (c) => (c.name === 'module' ? 'js/module.js' : 'js/chunks/[name].js') },
}
```

```ts
import * as MudTail from 'mudtail/blazor';
export default function init(ctx: { moduleId: string }) {
  MudTail.init({ autoInit: true });
  return { ...MudTail, moduleId: ctx.moduleId, dispose() { MudTail.dispose(); } };
}
```

## 3. Bugs fixed and edge cases to avoid

- **`module.js` was tree-shaken to nothing** because a Vite app build drops entry exports. Fixed with `preserveEntrySignatures: 'exports-only'`.
- **Code splitting breaks under blob-URL imports.** `module.js` must stay self-contained. MudTail's own library build may split (MudTail code-splitting PR), but the layout bundle may not.
- **`init` reads only `THEME_KEYS` plus the locale and direction keys.** Unknown keys such as moduleHost's `{ moduleId }` are ignored; never pass a whole options object into `updateTheme`.
- **Shared runtime caveat:** because every module shares one runtime, a module calling the global `dispose()` would tear down **other modules'** handles. Modules dispose their own handles; only the layout calls the global `dispose()`.
- **`behavior(name, el)` can return `null`** (the markup didn't fit). Check it in C#.
- **Disposed `DotNetObjectReference`:** the callback errors are swallowed. Still dispose handles before the reference.
- **Leak check:** after navigating away, `activeCount()` should return to its earlier value. This was verified with the plugin countdown (`activeCount` → 0).

## 4. Pending tasks and next steps

- [ ] Typed C# wrappers (a `MudTailInterop` service with `CreateAsync<THandle>`), so pages don't use string names.
- [ ] Let modules dispose "their" handles in one call (for example, tag handles with the calling `moduleId`). Today `init` ignores `moduleId`.
- [ ] End-to-end run inside the real Blazor host for dock, datatable and imageEditor (only the static demo and the plugin path were checked in a browser).
