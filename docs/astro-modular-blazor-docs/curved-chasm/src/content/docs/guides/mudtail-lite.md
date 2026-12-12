---
title: MudTail Lite
description: The core-only MudTail build for public sites. A 26 KB stylesheet and a core JavaScript entry, with every other part (data table, dialogs, tabs, windows, editors) as a plugin you add with one line.
sidebar:
  order: 16
---

The full MudTail (`mudtail.css`, `mudtail`) carries every component. A public site (news, a landing page, a form) uses a
few of them. **Lite** is the same code split in two: a **core** that holds what almost every page needs, and
**plugins**, one per other part, that you bring in only where you use them. The full build is unchanged.

## What is in the core, and what is a plugin

| | Core (always loaded) | Plugins (opt in) |
| --- | --- | --- |
| **CSS** `mudtail.lite.css` | Theme tokens (light and dark), base, layout grid, typography, elevation and rounding, buttons, forms, cards | `datatable`, `dialogs`, `windows`, `drawers`, `tabs`, `appbar`, `accordion`, `loading`, `progress`, `edit-form`, `stat-hero`, `lookups`, `df-blocks` |
| **JS** `mudtail/lite` | Theme, i18n and direction (Arabic included), icons, the `data-mud` behaviours, the plugin system, the button, the tooltip, the form validators | `accordion`, `datatable`, `designer`, `dialogs`, `dock`, `drawers`, `edit-form`, `explorer`, `image-editor`, `loading`, `lookups`, `monaco`, `progress`, `richtext`, `stat-hero`, `tabs`, `tree`, `windows` |

The heavy editors (`monaco`, `richtext`, `image-editor`, `designer`, `explorer`, `dock`, `tree`) are JS plugins whose
styles are the packs in `dist/packs/` (`monaco.css`, `richtext.css`, `tree.css` and so on), which you link only on pages
that use them. They are not part of Lite's CSS plugins.

## Sizes

From a local build of `main` (`npm run build:css:lite` and `npm run build:lite`), raw bytes:

| Piece | Full | Lite |
| --- | --- | --- |
| CSS | `mudtail.css` 230,805 (34,844 gzipped) | `mudtail.lite.css` **26,085** (5,004 gzipped) |
| JS entry | `mudtail.js` 490,647 (one file; 130,195 gzipped) | `mudtail.lite.js` 57,588, plus the 7 shared chunks it imports: **94,215 in 8 files** (about 31 KB gzipped) |

A plugin adds only its own part. The CSS plugins run from `appbar.css` (705) to `datatable.css` (14,397). Among the
JavaScript plugins, `tabs.js` is 2,760 and `datatable.js` is 47,061, on top of the core's chunks, which they share.

## Use the CSS

```html
<link rel="stylesheet" href="/node_modules/mudtail/dist/mudtail.lite.css" />
```

Or, from a bundler or an Astro layout, use the package export:

```js
import 'mudtail/mudtail.lite.css';
```

The core CSS holds the theme tokens, including the dark theme (`data-theme="dark"`). It is the same rules as the full
build, minus the plugins. It also styles the tooltip (`.mud-tooltip`) and the screen-reader text (`.mud-sr-only`), so the
core JS needs no plugin stylesheet for them. Autocomplete is styled by `lookups.css`.

### Add a plugin's CSS

A plugin's stylesheet is built to `dist/lite/plugins/<name>.css`. It uses the theme tokens, so **`mudtail.lite.css` must
be on the page too**. Link only the ones the page needs:

```html
<link rel="stylesheet" href="/node_modules/mudtail/dist/mudtail.lite.css" />
<link rel="stylesheet" href="/node_modules/mudtail/dist/lite/plugins/tabs.css" />
```

`mudtail/lite/plugins/*` is exported by the package, so a bundler can import it by name (`mudtail/lite/plugins/tabs.css`).

If you compile the Sass yourself, bring a plugin back into the lite build by uncommenting its line in
`src/styles/lite/mudtail.lite.scss` (for example `@use "plugins/tabs";`) and running `npm run build:css:lite`. A plugin
file is a single `@use` of the same Sass partial the full build uses, so the rules are identical.

## Use the JavaScript

```js
import { t, setLocale, initTheme, createMudButton } from 'mudtail/lite';
```

The core exports what the full build exports for those parts, under the same names: `initTheme`, `updateTheme`,
`t`, `setLocale`, `getDirection`, `setDirection`, `autoInit`, `registerBehavior`, `registerIcons`, `createMudButton`,
`attachTooltip`, the validators and the plugin API (`definePlugin`, `use`, `loadPlugin`).

It does **not** export the plugins' parts (`MudDataTable`, `MudTabs`, `MudDialog` and so on). Import them from their
plugin entry.

### Add a plugin's JavaScript

One import per plugin, named by the file:

```js
import 'mudtail/lite';                       // the core
import { MudTabs } from 'mudtail/lite/tabs'; // a plugin
```

A plugin's exports are the same names the full build exports for that part, so code written for the full build moves
over by changing the import path. For example `mudtail/lite/datatable` exports `MudDataTable` and the query helpers
(`createQuery`, `applyQuery`, `fromPagedResponse` and the others), and `mudtail/lite/windows` exports `openWindow`,
`getWindowManager`, `MudWindow` and `MudWindowManager`.

The core and the plugins are built together and share their chunks (`dist/lite/chunks/`), so the **theme, the locale, the
icons and the behaviours exist once per page**. Do not load `mudtail` (the full build) and a Lite
plugin on the same page: each would hold its own copy of that state.

`gsap`, `lucide` and `monaco-editor` stay external in this build. They resolve from MudTail's dependencies in a bundler.

## Pair a plugin's CSS and JS

The CSS and JS plugins of the same name go together:

| Part | CSS plugin | JS plugin |
| --- | --- | --- |
| Tabs | `lite/plugins/tabs.css` | `mudtail/lite/tabs` |
| Data table | `lite/plugins/datatable.css` | `mudtail/lite/datatable` |
| Dialogs | `lite/plugins/dialogs.css` | `mudtail/lite/dialogs` |
| Windows | `lite/plugins/windows.css` | `mudtail/lite/windows` |
| Drawers | `lite/plugins/drawers.css` | `mudtail/lite/drawers` |
| Accordion | `lite/plugins/accordion.css` | `mudtail/lite/accordion` |
| Loading | `lite/plugins/loading.css` | `mudtail/lite/loading` |
| Progress | `lite/plugins/progress.css` | `mudtail/lite/progress` |
| Edit form | `lite/plugins/edit-form.css` | `mudtail/lite/edit-form` |
| Stat card | `lite/plugins/stat-hero.css` | `mudtail/lite/stat-hero` |
| Lookups (autocomplete) | `lite/plugins/lookups.css` | `mudtail/lite/lookups` |

`appbar` and `df-blocks` are CSS plugins with no JS plugin. `dock`, `tree`, `explorer`, `image-editor`, `monaco`,
`richtext` and `designer` are JS plugins whose styles are the packs in `dist/packs/`.

## Learn it step by step

The MudTail demo has a four-page tutorial for Lite, with 12 live examples that load only Lite files. Start the demo
(`npx vite --port 3001` in `src/MudTail`, see [Hosting](/guides/hosting/)), then open:

1. [Start here](http://localhost:3001/#/components/lite): is Lite right for your site, what it saves, and your first page.
2. [The stylesheet](http://localhost:3001/#/components/lite-css): link the file, buttons, cards on the grid, a form, and adding one part.
3. [The script](http://localhost:3001/#/components/lite-js): behaviours for your markup, adding tabs and the data table, and loading a part only when needed.
4. [Theme and RTL](http://localhost:3001/#/components/lite-theme): theme with CSS only, Arabic and right to left, and moving to the full version.

The tutorial is in English and Arabic. These links work only while the demo is running on your machine.

## Build it

From `src/MudTail`:

```bash
npm run build           # runs build:lib, build:lite, ..., build:css and build:css:lite
npm run build:lite      # only the JavaScript (vite build --mode lite)
npm run build:css:lite  # only the stylesheets (sass, from src/styles/lite)
```

The JavaScript build finds a plugin for every file in `src/lite/plugins/`, so adding a part means adding one file there
that re-exports from the part's module (see the others), then `npm run build:lite`. The package maps `./lite/*` to
`dist/lite/plugins/*.js`, so the import works with no further change.

## Tests

`npm test` covers the split:

- The Lite stylesheet keeps the core (buttons, cards, inputs, the ripple, the theme tokens and the dark theme) and has
  none of the plugins' selectors (`.mud-datatable`, `.mud-dialog`, `.mud-tabs`, `.mud-drawer` and the rest). The full
  build still has them.
- Every CSS plugin compiles to its own non-empty stylesheet, and one `@use` line adds a plugin back.
- The core's source graph reaches no excluded part. The built core has none of the excluded parts' code, and each such
  marker is found in its own plugin.
- Every plugin loads from `dist`. The core exports the core API and not the plugins.

:::note[Not checked]
This page is written from the source, the tests and a local build of `main`. Lite has not been loaded in a browser
for it, and the Sass `@use` route (uncommenting a plugin line) was not run.
:::
