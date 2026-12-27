---
title: MudTail in Astro
description: Install MudTail in an Astro site, load its CSS and tokens, start the data-mud behaviours and keep the theme in sync with Blazor.
sidebar:
  order: 2
---

MudTail is plain CSS plus vanilla JavaScript, so it needs no Astro integration. The `UI.MudTail` module
already consumes it the same way (`modules/client/UI.MudTail/node-app`), and an Astro site can copy that setup.

## Install

MudTail is a local package (`src/MudTail`, `"private": true`). Reference it with a `file:` dependency and build it
once so its `dist/` exists:

```bash
npm --prefix src/MudTail run build
npm install ../../src/MudTail      # from the Astro project; adjust the relative path
```

```json title="package.json"
{
  "dependencies": {
    "mudtail": "file:../../src/MudTail"
  }
}
```

The package exports:

| Import | Contents |
| --- | --- |
| `mudtail` | ES module; `gsap` and `lucide` resolved from its dependencies. Use this in Astro. |
| `mudtail/mudtail.css` | Component styles and the `--mud-palette-*` tokens, light and dark |
| `mudtail/tailwind.css` | Tailwind v4 preset that maps the tokens to utilities |
| `mudtail/mudtail.lite.css`, `mudtail/lite` | The core-only build, with plugins you add. See [MudTail Lite](/guides/mudtail-lite/) |
| `mudtail/blazor` | Self-contained interop module for `IJSRuntime`. Not needed in Astro. |
| `mudtail/video`, `mudtail/video/player` | Video player with ads and its editor: see [Video player](/guides/mudtail-video/) |
| `mudtail/video/site` | The player for server-written pages, without the MudTail runtime |
| `mudtail/animator`, `mudtail/animator/player` | The Animator Studio plugin, and playback only |
| `mudtail/ads`, `mudtail/ads/site` | Ad slots and consent: see [Ads Server site integration](/ads-server/site-integration/) |
| `mudtail/richtext` | Rich text editor plugin: see [Rich text editor](/guides/mudtail-richtext/) |
| `mudtail/xr`, `mudtail/xr/player` | 3D, VR and AR scenes: see [XR](/guides/mudtail-xr/) |
| `mudtail/journal-entry-grid` | Debit and credit grid: see [Journal Entry Grid](/guides/mudtail-journal-grid/) |
| `mudtail/json-diagram` | JSON as a tree and a diagram, export to SVG and PNG: see [JSON Diagram Viewer](/guides/mudtail-json-diagram/) |

The [Calendar](/guides/mudtail-calendar/) and [Task calendar](/guides/mudtail-task-calendar/) plugins have no package
export yet.

## Load the styles

Import the CSS once, in the layout every page uses:

```astro title="src/layouts/Site.astro"
---
import 'mudtail/mudtail.css';
const { title, lang = 'en', dir = 'ltr' } = Astro.props;
---
<html lang={lang} dir={dir}>
  <head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title>{title}</title>
  </head>
  <body>
    <div class="mud-site">
      <slot />
    </div>
  </body>
</html>
```

### With Tailwind

Add Tailwind with its Vite plugin, then import the MudTail preset after Tailwind and point `@source` at your
`.astro` files:

```js title="astro.config.mjs"
import { defineConfig } from 'astro/config';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  vite: { plugins: [tailwindcss()] },
});
```

```css title="src/styles/site.css"
@import "tailwindcss";
@import "mudtail/tailwind.css";
@source "../**/*.astro";
```

The preset gives you `bg-primary`, `bg-surface`, `text-ink`, `text-ink-muted`, `border-line`, `rounded-mud` and the
`dark:` variant bound to `[data-theme="dark"]`, all following the live theme.

## Start the behaviours

A `<script>` in an Astro component is bundled and runs once per page. Start MudTail there:

```astro title="src/components/MudTail.astro"
<script>
  import { initTheme, autoInit } from 'mudtail';

  initTheme();               // applies the saved theme (palette, radius, dark mode) to <html>
  autoInit(document.body);   // every data-mud="…" and data-mud-reveal element on the page
</script>
```

Include `<MudTail />` in the layout. Markup is the same one the Razor layouts render, for example the
`PublicLayout` masthead:

```astro
<button type="button" class="mud-icon-btn mud-theme-toggle" data-mud="theme-toggle" aria-label="Dark mode">…</button>
<div class="mud-reading-progress" data-mud="reading-progress" aria-hidden="true"></div>
<nav class="mud-mega-nav" id="site-nav" data-mud="mega-nav" aria-label="Main">…</nav>
```

:::caution[Attributes MudTail owns]
Behaviours set `aria-expanded`, `aria-pressed`, `data-open`, `data-state`, `data-enhanced` and
`data-mud-revealed` themselves. Do not write them in your markup, in Astro or in Razor.
:::

### With view transitions

Astro's `<ClientRouter />` swaps the page body without a full reload, so the behaviours must follow:

```astro
<script>
  import { initTheme, autoInit } from 'mudtail';

  let mud: { dispose(): void } | undefined;
  document.addEventListener('astro:page-load', () => {
    initTheme();
    mud = autoInit(document.body);
  });
  document.addEventListener('astro:before-swap', () => mud?.dispose());
</script>
```

## One theme for both apps

`updateTheme()` saves the theme to `localStorage` and raises a `mud-theme-changed` event. Astro and the Blazor
client on the **same origin** read the same saved theme, so a user who switches to dark mode in the app sees the
public site dark too. Nothing else is needed.

## Arabic and right-to-left

MudTail follows `dir` on `<html>`. Render `dir="rtl" lang="ar"` from the layout for Arabic pages (Astro's i18n
routing gives you `Astro.currentLocale`). Then call `setLocale('ar')` in the page script: the Arabic catalog ships
with MudTail, so its own texts (data table, lightbox, ticker, dialogs) switch language, and `dir` is set from the
language.

```astro
---
const isAr = Astro.currentLocale === 'ar';
---
<html lang={isAr ? 'ar' : 'en'} dir={isAr ? 'rtl' : 'ltr'}>
```

## Recent MudTail changes

Since 20 December, in `UI.MudTail` and the packages (hosts that installed the `UI.MudTail` client module keep the old
scripts until the module is uploaded again):

- **Calendars and lines grid.** `MudTailCalendar` and `MudTailTaskCalendar` ship ([Calendar](/guides/mudtail-calendar/),
  [Task calendar](/guides/mudtail-task-calendar/)), and the Journal Entry Grid plugin gained `document-lines-grid`
  (Blazor `MudTailLinesGrid`) for invoice and order lines: [Document lines](/guides/mudtail-journal-grid/#document-lines).
- **Video.** Google's ads through the IMA SDK, and our own ads counted without consent
  ([Video player](/guides/mudtail-video/)). The Ads Server serves the plans ([Video ads](/ads-server/video-ads/)).
- **Ads.** House ads, the house bidder in the Prebid auction and refresh in the ads plugin
  ([House campaigns](/ads-server/house-campaigns/), [Ad refresh](/ads-server/ad-refresh/)). The Prebid file grew from
  about 302 KB to 307 KB with the house bidder.
- **Animator page slider.** Slides follow the reading direction (arrow keys, swipe and arrows mirror in RTL), announce the
  current slide, have a pause button and a no-JavaScript fallback list, and load images lazily. The player edition
  (`mudtail/animator/player`) now loads each GSAP plugin as its own chunk, only when the scene uses it (about 34 KB gzipped,
  down from about 108 KB). **Breaking, player edition only:** `registerAnimatorPlugins` is no longer exported there, and
  code that calls `createPlayer()` directly must `await api.prepare(scene)` first. Anything that copies the player by file
  name must copy its chunks too. There is a `mudtail-page-slider` document (slides of kind simple, designed, post or query)
  and a `data-mud="page-slider"` behaviour that reads a server-rendered list; Module.Site loads the standalone
  `mudtail.slider.site.js`, which `UI.MudTail` keeps in `js/plugins` with its chunks. Touch swipe, a screen reader,
  reduced motion and a page with JavaScript off were not tried; no Blazor wrapper or server renderer yet.
- **Dark theme.** The dark theme sets `color-scheme`, and every `select` option and `optgroup` uses the palette's
  surface and text colours, so native controls and open lists are readable. The open native list itself could not be
  captured in a screenshot.
- **Style tokens.** A picture, video, audio or iframe at `data-mb-width="full"` keeps `max-inline-size: 100%`, so it is
  never wider than the page. A display value has no margin above or below, so **Spacing** alone sets the gap: pages that
  load `mudtail.min.css` and show a display get tighter (a headline to summary gap went from 52 to 16 px on the demo).
