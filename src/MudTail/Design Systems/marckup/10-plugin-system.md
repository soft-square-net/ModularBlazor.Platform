# MudTail: The Plugin System (Vanilla JS + Tailwind + Blazor)

> Standalone knowledge file for MudTail's extension mechanism (`src/core/plugins.js`, `src/core/plugin-tokens.js`): defining, installing, loading at runtime and removing plugins that add components, `data-mud` behaviours, icons, translations, styles and design tokens; the Tailwind CLI for plugin tokens; the Blazor interop functions; and the sample **countdown** plugin.

## 1. Architectural decisions and business logic

- **A plugin is a plain object**, optionally checked by `definePlugin` (which validates and freezes it, so mistakes are reported when the plugin is written, not when it is installed):
  - `name`, `version`, `description`, `requires: { mudtail: '^0.1.0', otherPlugin: '…' }`
  - Declarative parts: `tokens`, `styles`, `icons`, `messages`, `behaviors`, `components`
  - `setup(ctx, options)`, whose return value is the plugin's **API**.
- **A plugin imports nothing.** A plugin loaded from a URL at runtime can't `import 'mudtail'`, because the browser has no bundler to resolve it. The context hands it the whole public API (`ctx.mudtail`) and GSAP (`ctx.gsap`), so **one file works both bundled (`use`) and loaded at runtime (`loadPlugin`)**.
- **Everything a plugin registers is recorded and undone** by `removePlugin(name)`: components and their live instances, behaviours (live instances detached), icons, styles, tokens, listeners, and handles created with `ctx.handle()`.
  - `force` also removes plugins that depend on it. Without `force`, removing a plugin others depend on throws.
- **Safe installs:**
  - A failed `setup` is **rolled back**.
  - An async `setup` resolves through `record.ready`.
  - Installing the **same definition twice** returns the first record.
  - **A different plugin with the same name** throws unless `{ replace: true }` is passed. This is why the full and player Animator builds can't both be on a page.
- **Built-in component names are reserved.** The Blazor interop calls `reserveComponentNames(Object.keys(factories))`, so a plugin can't take `datatable` and similar names.
- **Version checks:**
  - `satisfies(version, range)` supports `^ ~ >= > <= < =`, `||` and `*`.
  - `MUDTAIL_VERSION = '0.1.0'`, kept equal to `package.json` by a test.
- **Styles** are injected into `@layer components` by default (`setPluginStyleLayer(layer)` changes it). Unlayered app CSS therefore wins, as it should.
- **Tokens** become `--mud-<key>` custom properties with light and dark values, so they follow dark mode. The Tailwind CLI turns them into utilities (`bg-countdown-digit-bg`, …).
- **Window events:** `mud-plugin-installed` and `mud-plugin-removed`, with `{ name, version }`.
- **Late behaviours:** see file 04. `registerBehavior` refreshes running `autoInit` controllers, and `unregisterBehavior` or a replacement detaches the old instances.

## 2. Working code

### Writing a plugin

```js
// countdown.plugin.js (no imports)
export default {
  name: 'countdown', version: '1.0.0', requires: { mudtail: '^0.1.0' },
  tokens: {
    'countdown-digit-bg': { light: '#1f2937', dark: '#e5e7eb' },          // light / dark values
    'countdown-digit-fg': { light: '#f9fafb', dark: '#111827' },
    'countdown-accent': 'var(--mud-palette-primary)',                    // one value for both
    'countdown-gap': { value: '.375rem', tailwind: 'spacing' },          // choose the Tailwind namespace
  },
  styles: STYLES,                                                    // string → @layer components
  icons: { timer: '<circle cx="12" cy="13" r="8"/><path d="M12 9v4l2 2"/>' },   // inner SVG or a Lucide node
  messages: { ar: { 'countdown.days': 'أيام', 'countdown.hours': 'ساعات' } },
  behaviors: { countdown: (el, ctx) => { /* reads [data-unit], writes data-value */ return { dispose() {} }; } },
  components: {
    countdown: (host, options, emit, ctx) => {                       // options: to, label, units, size
      // emit('tick', { days, hours, minutes, seconds, total }) every second; emit('done') at zero
      return { setTarget(to) {}, remaining() {}, getElement() {}, dispose() {} };
    },
  },
  setup(ctx, options) {
    ctx.on('locale', () => {});                                      // 'theme' | 'locale' | 'direction' | any window event
    return { remaining(to) {}, format(ms) {}, pauseAll() {}, resumeAll() {}, count() {} };   // → getPlugin('countdown')
  },
};
```

**The context `ctx`:**

| Group | Members |
| --- | --- |
| Registration | `component`, `behavior`, `icons`, `messages`, `styles`, `tokens` (the same as the declarative fields, but at runtime) |
| Events and links | `on(event, fn)` (auto-removed), `emit(event, detail)` raises `mud-plugin:<name>:<event>`, `plugin(other)` gets another plugin's API |
| Lifecycle | `track(fn \| { dispose })` (runs on remove), `handle(obj)` (idempotent dispose; joins the Blazor live set and `activeCount()`), `signal` (an AbortSignal aborted on remove) |
| Services | `mudtail` (the whole public API), `gsap`, `t`, `emitter(target)` (turns a DotNetObjectReference, a function or a handler map into `emit`), `name`, `version`, `options` |

### Installing

```js
import { use, usePlugins, loadPlugin, removePlugin, getPlugin, hasPlugin, listPlugins,
         createComponent, registerComponent, satisfies } from 'mudtail';
import countdown from './plugins/countdown.plugin.js';

use(countdown, { locale: 'ar' });                                    // bundled
await loadPlugin('./plugins/countdown.plugin.js');                  // runtime; URL resolved against document.baseURI
const cd = createComponent('countdown', host, { to: '2026-11-12T19:45:00Z', label: 'Kick-off', units: ['hours','minutes','seconds'] },
                           (name, payload) => console.log(name, payload));
getPlugin('countdown').pauseAll();
removePlugin('countdown');                                          // or { force: true }
```

```html
<!-- behaviour form: markup rendered by the server or Razor -->
<div data-mud="countdown" data-to="2026-11-12T19:45:00Z">
  <span data-unit="hours"></span>:<span data-unit="minutes"></span>:<span data-unit="seconds"></span>
</div>
```

### Tailwind utilities for plugin tokens

```bash
npx mudtail-plugin-css ./plugins/countdown.plugin.js --source ./plugins --out src/styles/plugins.css
```

```css
@import "mudtail/tailwind.css";
@import "./plugins.css";      /* bg-countdown-digit-bg, text-countdown-accent, … */
```

- The bin `mudtail-plugin-css` runs `scripts/plugin-tailwind.mjs`, which imports the dependency-free `src/core/plugin-tokens.js` (Node can run it without a DOM).
- `package.json` `files` includes `src/core/plugin-tokens.js` and `scripts`.

### Blazor

```csharp
var info = await mud.InvokeAsync<PluginInfo>("loadPlugin", "./_content/My.Plugins/countdown.plugin.js", new { locale = "ar" });
// info: { name, version, description, components, behaviors }; resolves after an async setup has finished
var countdown = await mud.InvokeAsync<IJSObjectReference>("create", "countdown", host,
    new { to = kickOff, label = "Kick-off" }, DotNetObjectReference.Create(this));   // OnMudEvent("tick" | "done")
var api = await mud.InvokeAsync<IJSObjectReference>("plugin", "countdown");
var left = await mud.InvokeAsync<double>("invokePlugin", "countdown", "remaining", kickOff);
var all = await mud.InvokeAsync<PluginInfo[]>("plugins");
_obs = await mud.InvokeAsync<IJSObjectReference>("observePlugins", dotNetRef);       // OnMudEvent("plugin", { action, name, version })
await mud.InvokeVoidAsync("removePlugin", "countdown", false);
```

- `create` falls back to plugin components.
- `componentNames()` merges the built-in and plugin lists.
- `setHandleTracker` puts the handles plugins create into the interop's live set, so `dispose()` and `activeCount()` include them.

### Demo

- **Sidebar:** a collapsible **Plugins** group. It holds `PLUGIN_PAGES = [{ ...PLUGINS_PAGE, navLabel: 'Overview' }, COUNTDOWN_PAGE, ANIMATOR_PAGE]` in `demo/views/components/index.js`. The group opens automatically once per active page through the `autoOpened` Map in `NavigationSidebar.js`, and can be collapsed again.
- **Pages:** `demo/views/components/plugins.js` and `countdown.js` (icon `timer`).
- **Styles and Arabic:** `demo/styles/plugins.css` is generated by the CLI and imported by `demo.css`. The Arabic texts are in `demo/i18n/ar/plugins.js` and `countdown.js`.
- **New icons:** `plugin` (Puzzle) and `timer` (Timer). `registerIcons` / `unregisterIcons` / `hasIcon` accept a Lucide node or an inner-SVG string.

## 3. Bugs fixed and edge cases to avoid

- **Stale behaviour after a reinstall:** autoInit skipped elements whose behaviour name was "already attached", so the new factory never ran. Fixed with `detach(name)` on register (replace) and unregister.
- **Plugins sidebar group couldn't be collapsed** while one of its pages was active. Fixed with the `autoOpened` Map, so the group opens automatically only once per page.
- **The countdown without a days unit showed 26h as `02`.** `split(ms, shown)` now folds hidden larger units into the largest unit shown (26:00:00).
- **Bash heredocs garbled regexes** (`NAME` and `VERSION` in plugin-tokens.js). Write plugin source with an editor, not a shell heredoc.
- **The runtime URL** is resolved against `document.baseURI`. In Blazor, use `./_content/<Assembly>/…`, not an absolute disk path.
- **Bare `import 'mudtail'`** inside a runtime-loaded plugin fails in the browser. Use `ctx.mudtail` and `ctx.gsap`.
- **Two plugins with one name** (for example both Animator builds): the second throws. Pass `{ replace: true }` only when swapping on purpose.
- **Verified in the browser:** install and remove, tokens in light and dark mode, styles, Tailwind utilities, Arabic, and the Blazor path (loadPlugin URL → create → OnMudEvent tick and done → plugin / invokePlugin → dispose → `activeCount` 0). There are 12 plugin tests; at that point the suite had 80 tests and lint and builds passed.

## 4. Pending tasks and next steps

- [ ] A plugin template or starter repo (`npm create mudtail-plugin`), with a Razor Class Library wrapper so plugins ship as `_content/<Assembly>/x.plugin.js`.
- [ ] TypeScript types for `definePlugin` and `ctx`.
- [ ] Plugin discovery from the backend (client modules could list their plugins in the module manifest and load them on activation).
