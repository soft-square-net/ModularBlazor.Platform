# MudTail: The Demo App (Admin Showcase, Component Pages, Routing, Theme Studio, Public Site)

> Standalone knowledge file for `demo/`: the admin-style showcase that documents every MudTail component, its hash router, the component-page registry and template, the sidebar groups, the Theme Studio drawer, the IDE dock page, and the separate public front page (`site.html`) and Animator Studio page (`animator.html`). The demo is **not** part of the library build: it imports `mudtail` like any app would.

## 1. Architectural decisions and business logic

- **Library vs demo** (file 01): `src/` is the published library, and `demo/` is a Vite app that consumes it through the `mudtail` alias. Anything the demo needs that an app would also need belongs in `src/`.
- **Three HTML entry points:**
  - `demo/index.html`: the admin showcase (`demo/main.js`, the `MudApp` class).
  - `demo/site.html`: the fictional news, sport and culture front page (`demo/site/main.js`, data in `demo/site/data.js`). File 04 covers it.
  - `demo/animator.html`: the Animator Studio (`?template=…`). File 11 covers it.
- **Every view has a URL** (hash routing), so refresh and the back button work: `#/` (dashboard), `#/dock` (IDE layout), `#/docs`, `#/components/<id>`. An unknown id falls back to the dashboard.
- **One registry drives both the sidebar and the router** (`demo/views/components/index.js`):
  - `COMPONENT_PAGES` (core pages, data table, loading, progress, tree, image editor, editorial pages)
  - `FORM_PAGES`
  - `PLUGIN_PAGES = [{ ...PLUGINS_PAGE, navLabel: 'Overview' }, COUNTDOWN_PAGE, ANIMATOR_PAGE]`
  - `findComponentPage(id)` resolves a route, and `componentNavItems()` builds the sidebar (components, then the collapsible **Forms** and **Plugins** groups).
  - The README says "all 40 component pages".
- **One page template** (`demo/views/components/page.js`, `componentPage`): a header (breadcrumb trail, title, lead, kinds chips such as CSS / JS / Behaviour / Blazor), live examples with their source, and API tables.
  - An example gives either `html` (rendered live and shown as code) or `mount(previewEl)` (returns an optional dispose) together with `code`.
  - `code: false` hides the code panel (guidance examples).
  - The page runs `autoInit` on its previews and disposes everything when you leave.
- **Sidebar** (`NavigationSidebar.js`):
  - Groups open automatically **once per active page** (the `autoOpened` Map), so they can still be collapsed.
  - Below 1024px it is an overlay drawer opened from ☰ (file 05).
- **Theme Studio** (`ThemeEditor.js`): a drawer to pick the primary and secondary palettes, the border radius, dark mode and **Digits** (Auto / Western / Arabic-Indic), with SCSS and CSS export (`generateScssExport`, `generateCssExport`). It calls `updateTheme`.
- **Language switch:** `languageButton()` in the app bar (العربية / English). The whole demo is translated by the English-keyed catalog in `demo/i18n` (file 03).
- **IDE page** (`VSDockLayout.js`): MudDock with explorer, editor, output and toolbox panels. The layout is saved under a per-locale key (file 08).

## 2. Working code

### Adding a component page

```js
// demo/views/components/myThing.js
import { componentPage, dedent } from './page.js';
import { MyThing } from 'mudtail';

export const MY_THING_PAGE = {
  id: 'my-thing', label: 'My thing', icon: 'sparkles',
  render: () => componentPage({
    title: 'My thing',
    lead: 'What it is for, in one paragraph.',
    kinds: ['JS', 'Blazor'],
    examples: [
      { title: 'Basic', html: '<div class="mud-my-thing">…</div>' },
      { title: 'From code', code: dedent(`new MyThing({ … })`), mount: (el) => { const t = new MyThing({}); el.append(t.getElement()); return () => t.dispose(); } },
      { title: 'When to use it', description: '…', code: false },
    ],
    api: [{ title: 'Options', rows: [['value', 'number, 0–100']] }],
  }),
};
// then: import it in index.js, add it to COMPONENT_PAGES (or a group),
// and add demo/i18n/ar/myThing.js + register it in ar/index.js (check with __i18nMissing() → [])
```

### Router (`demo/main.js`)

```js
function viewFromHash(hash) {
  const path = (hash || '').replace(/^#\/?/, '');
  if (path === 'dock') return 'vsdock';
  if (path === 'docs') return 'docs';
  const m = path.match(/^components\/([\w-]+)$/);
  if (m && findComponentPage(m[1])) return `component:${m[1]}`;
  return 'dashboard';
}
window.addEventListener('hashchange', () => this.switchView(viewFromHash(location.hash)));
```

### Commands

```bash
npm run dev          # Vite dev server for the demo (index.html, site.html, animator.html)
npm run build:demo   # static demo build (not part of the package)
npm test             # node --test via tsx over src/**/*.test.*
npm run lint         # tsc --noEmit
```

## 3. Bugs fixed and edge cases to avoid

- **Sidebar groups couldn't be collapsed** while their page was active. Fixed with the `autoOpened` Map.
- **Big empty space under the app bar** on tablet and phone: the sidebar was a full-height first row. It is now an overlay drawer below 1024px.
- **Validators return `.error`, not `.message`.** The forms pages were fixed (file 05).
- **Infinite MutationObserver loop** in the demo localizer when a translation equalled its source. Only write the value when it changes (file 03).
- **Every new page needs its Arabic catalog file,** or `__i18nMissing()` reports it.
- **Don't leave the demo locale changed** after testing (`localStorage.mud_locale`).
- **A hidden browser pane pauses GSAP.** Animation checks need a visible pane, or stepping GSAP by hand.

## 4. Pending tasks and next steps

- [ ] Automated DOM or e2e tests (Playwright) for the demo pages and the behaviours.
- [ ] The Astro documentation site was done in its own session. Keep the demo pages and the docs in sync, or generate one from the other.
- [ ] Optional: feed the Ctrl+K `GlobalSearch` dialog from `componentNavItems()`, so every component page is searchable.
