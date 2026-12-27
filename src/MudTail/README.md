# MudTail

MudTail is a Material-style UI framework built with Tailwind CSS v4, vanilla JavaScript and GSAP. It is the design system behind the Blazor WebAssembly client layouts and the public sites built on them (news, sports, art).

## Layout

```
src/                  the library (everything published)
  index.js            public JS API; anything not exported here is internal
  blazor.js           Blazor interop module (IJSObjectReference-friendly)
  core/               theme, design tokens, form validators, GSAP animations, icons
  components/         MudButton, MudDialog, MudDrawer, MudTabs, MudAccordion, MudTooltip, MudAutocomplete
  behaviors/          autoInit + the data-mud behaviours (ticker, score strip, lightbox, mega-nav, reading progress, reveal, theme toggle)
  dock/               MudDock: IDE docking layout (model.js = the layout tree, MudDock.js = the view)
  datatable/          MudDataTable + the shared query engine (client evaluation, PaginationFilter query strings)
  explorer/           MudExplorer: a Windows 11 style file explorer (tabs, address bar, command bar, navigation and
                      details panes, six views, selection, rename, drag and drop) and its parts: MudFileView,
                      MudCommandBar, MudAddressBar, MudContextMenu, and the pure model (sorting, selection, history)
  designer/           MudCanvas: the Content Designer's design surface (geometry.js = the pure gesture rules)
  monaco/             MudMonaco: the self-hosted Monaco editor (runtime.js = Monaco's modules, languages.js = pure parts),
                      MudMonacoDiff (its diff editor) and lineDiff.js (the fallback diff)
  windows/            The window manager: non-modal windows, the taskbar (model.js = the pure parts)
  lite/               MudTail Lite's script: the core entry (index.js) and one entry per opt-in part (plugins/)
  locales/            message packs for MudTail's own UI (ar.js: Arabic)
  xr/                 the XR plugin: player and scene Designer (engine/ = everything that imports Three.js)
  styles/             SCSS sources (mudtail.scss entry) and the Tailwind preset (tailwind.css)
demo/                 the showcase; it uses the library only through `mudtail`
  i18n/               demo languages: the localizer and the Arabic catalog (ar/*.js)
  index.html          framework dashboard: a page per component (#/components/<id>), Forms sub-group, theme studio, docs
  site.html           public-site showcase: a news / sport / culture front page using every editorial component
dist/                 build output (git-ignored)
```

## Commands

| Command | What it does |
| --- | --- |
| `npm run dev` | Showcase at http://localhost:3000 (dashboard) and http://localhost:3000/site.html (public site) |
| `npm run build` | Library outputs into `dist/` (see below) |
| `npm run build:demo` | Showcase app into `dist-demo/` |
| `npm test` | Unit tests (`node --test` through tsx) |
| `npm run lint` | Type-check |

## Build outputs

| File | For |
| --- | --- |
| `dist/mudtail.js` | ES module for apps that bundle (gsap, lucide and monaco-editor stay external, resolved from its dependencies) |
| `dist/mudtail.blazor.js` | Self-contained ES module (gsap bundled) for Blazor's `JS.InvokeAsync("import", ...)` |
| `dist/mudtail.css` | Component styles and `--mud-palette-*` tokens, light and dark: everything, in one sheet |
| `dist/mudtail.core.css` | The same without the packs below: what an app loads up front |
| `dist/packs/*.css` | `site` (editorial, sports, gallery, the `mud-site` shell), `dock`, `tree`, `image-editor`, `explorer`, `designer`, `editorial` (the `data-mb-*` style tokens), `monaco` (with Monaco's own stylesheet); each needs the core sheet |
| `dist/chunks/*.js` | The code of `dock`, `tree`, `image-editor`, `explorer`, `designer` and `monaco` (Monaco itself is one more chunk), which `mudtail.blazor.js` imports on first use |
| `dist/monaco/*.worker.js` | Monaco's web workers (editor, JSON, CSS, HTML), served next to the chunks; see `setMonacoBase` |
| `dist/mudtail.lite.css`, `dist/mudtail.lite.js` | MudTail Lite: the core only, for sites that need little; see [MudTail Lite](#mudtail-lite) |
| `dist/lite/plugins/<name>.css`, `<name>.js` | Lite's opt-in parts, one stylesheet and one script each (`dist/lite/chunks/` holds the code they share) |
| `dist/tailwind.css` | Tailwind v4 preset mapping the tokens to utilities |
| `dist/mudtail.xr.js` | The XR plugin, player and Designer (`mudtail/xr`, or `loadPlugin`); Three.js is in `chunks/xr-*.js`, fetched when a scene comes near the screen. See [3D, VR and AR](#3d-vr-and-ar-xr) |
| `dist/mudtail.xr.player.js` | The XR player-only edition (`mudtail/xr/player`) |
| `dist/mudtail.xr.embed.js` | The standalone player that "Export player" puts inside its one HTML file |
| `dist/mudtail.richtext.js` | The RichText plugin (`mudtail/richtext`, or `loadPlugin`): the WYSIWYG editor with ProseMirror inside; see [Rich text](#rich-text-mudrichtext-area-and-pack-richtext) |
| `dist/mudtail.json-diagram.js` | The JSON Diagram Viewer plugin (`mudtail/json-diagram`, or `loadPlugin`), styles included; see [JSON Diagram Viewer](#json-diagram-viewer-plugin) |
| `dist/mudtail.journal-entry-grid.js` | The Journal Entry Grid plugin (`mudtail/journal-entry-grid`, or `loadPlugin`), styles included; see [Journal Entry Grid](#journal-entry-grid-plugin) |
| `dist/mudtail.calendar.js`, `dist/mudtail.task-calendar.js` | The calendar plugins (`mudtail/calendar`, `mudtail/task-calendar`, or `loadPlugin`), styles included; see [Calendars](#calendars-plugins) |
| `dist/mudtail.ads.js` | The Ads plugin (`mudtail/ads`, or `loadPlugin`): Google Ad Manager slots; see [Ads](#ads-google-ad-manager) |
| `dist/mudtail.ads.site.js` | The Ads site edition: standalone, minified, for server-rendered pages without MudTail (UI.MudTail serves it from `js/plugins/`) |
| `dist/mudtail.prebid.js` | The custom Prebid.js build the ads plugin loads when its config has `prebid.enabled` (`npm run build:prebid`) |

## MudTail Lite

Lite is the same library cut to its core, for sites that need only a few parts. It has a stylesheet and a script; use either or both.

| Entry | Holds |
| --- | --- |
| `mudtail/mudtail.lite.css` | The theme tokens, base, grid, typography, buttons, forms, cards, the tooltip and `.mud-sr-only` |
| `mudtail/lite` | The theme, languages and direction, icons, `createMudButton`, `attachTooltip`, `showToast`, the form validators, the `data-mud` behaviours and the plugin system |

Every other part is one script and one stylesheet, added where it is used:

```js
import 'mudtail/mudtail.lite.css';
import { initTheme, attachTooltip } from 'mudtail/lite';
import { createAutocomplete } from 'mudtail/lite/lookups';
import 'mudtail/lite/plugins/lookups.css';

initTheme();
attachTooltip(document.querySelector('#save'), 'Save the article');
document.querySelector('#country').append(createAutocomplete({ label: 'Country', items: ['Egypt', 'Jordan'] }));
```

A part's stylesheet is `mudtail/lite/plugins/<name>.css`, or the pack `mudtail/packs/<name>.css` for the large components. Some parts draw another part's markup and need its stylesheet too:

| Script `mudtail/lite/…` | Exports | Stylesheets |
| --- | --- | --- |
| `accordion` | `MudAccordion` | `accordion` |
| `datatable` | `MudDataTable` and the query helpers | `datatable`; to add, edit or delete rows also `edit-form`, `dialogs`, `loading` |
| `dialogs` | `MudDialog` | `dialogs` |
| `calendar` | `calendar` (install it with `use`) | `calendar` |
| `drawers` | `MudDrawer` | `drawers` |
| `edit-form` | `MudEditForm`, `openEditDialog`, `confirmDialog`, `validateField` | `edit-form`, `dialogs`, `loading` |
| `journal-entry-grid` | `journalEntryGrid` (install it with `use`) | `journal-entry-grid` |
| `loading` | `createSpinner`, `showLoading`, `setButtonLoading`, `pageLoader` | `loading` |
| `lookups` | `createAutocomplete` | `lookups` |
| `progress` | `MudProgressLinear`, `MudProgressCircular` | `progress` |
| `stat-hero` | `createStatCard` | `stat-hero` |
| `tabs` | `MudTabs` | `tabs` |
| `task-calendar` | `taskCalendar` (install it with `use`) | `task-calendar` |
| `windows` | `openWindow`, `MudWindow`, `MudWindowManager` | `windows` |
| `designer` | `MudCanvas` | pack `designer`, with pack `editorial` for the pages it shows |
| `dock` | `MudDock` | pack `dock` |
| `explorer` | `MudExplorer` and its parts | packs `explorer`, `tree` |
| `image-editor` | `MudImageEditor` and the recipe functions | pack `image-editor`, with `loading`, `progress` |
| `monaco` | `MudMonaco`, `MudMonacoDiff` | pack `monaco` |
| `richtext` | `MudRichText` | pack `richtext` |
| `tree` | `MudTreeView` | pack `tree` |

- **Styles only.** `appbar` and `df-blocks` are stylesheets with no script.
- **Behaviours.** The `data-mud` behaviours are in the core script. The ones for public sites (ticker, score strip, mega-nav, lightbox, reading progress, reveal) are styled by the `site` pack, and `stat-bars` by `stat-hero.css`.
- **Rich text.** `mudtail` does not export `MudRichText`, so that its users do not carry ProseMirror. A bundler app imports it from `mudtail/lite/richtext`; Blazor loads it on first use.
- **One state.** The core script and the parts share their chunks, so there is one theme, one locale and one set of icons. Do not load `mudtail` and `mudtail/lite` on the same page: they are separate copies.
- **A fixed set of parts.** To have a part inside `mudtail.lite.css` itself, uncomment its `@use` line in `src/styles/lite/mudtail.lite.scss` and run `npm run build:css:lite`.
- **Adding a part.** Write `src/lite/plugins/<name>.js` and its stylesheet. `src/lite/classes.test.js` fails if the script uses a class that neither the Lite core nor the part's stylesheet has. When the class belongs to another part, name that part in the script's header: `// Also needs stylesheets: dialogs`.

## MudTail Bootstrapper

The bootstrapper builds one stylesheet and one script for the parts you pick, and leaves the rest out. It is for a page or an app that uses, say, tabs and a data table, and should not carry the drawers, the dock or the code editor.

```powershell
npm run bootstrap -- list                                  # the components, and what each requires
npm run bootstrap -- resolve datatable tabs                # what the selection pulls in, and what it leaves out
npm run bootstrap -- build my-admin datatable lookups      # writes dist/bootstrap/my-admin/my-admin.css and .js
npm run build:bootstrap                                    # the sample bundles in scripts/bootstrap/samples.json
```

- **Output.** `dist/bootstrap/<name>/<name>.css`, `<name>.js` and `report.json` (the selection, the added requires and the sizes). Load the stylesheet with a `<link>` and the script as a module. The bundle contains the core, so do not load `mudtail.lite` or `mudtail` on the same page: they would be a second copy of the state.
- **Core.** Every bundle has the lite core (theme tokens, base, grid, typography, buttons, forms, cards, tooltip, i18n, icons, behaviours, the plugin system). Picking nothing gives the core alone, and the core alone is the lite build.
- **Requires.** A part's `requires` are added to the selection, and `resolve` shows them under *added by requires*. The data table, for example, brings in the edit form, dialogs, loading and progress.
- **How it is built.** The stylesheet is a generated SCSS file that `@use`s the chosen partials, compiled by sass; the script is a generated module that re-exports the chosen lite entries, bundled by vite. Both use the same sources as the full and lite builds, so a bundle's rules and code are the library's own. The bundler removes what the chosen exports do not reach.
- **The manifest.** `scripts/bootstrap/manifest.mjs` lists every part: its stylesheet partials (`css`), its script entries (`js`), the modules it owns (`modules`), its `requires`, and its `markers` (class names, per channel, that only it contains). A part added to the lite build needs a line there too: the manifest test fails until it has one.
- **Tests.** `npm test` runs `scripts/bootstrap/*.test.mjs`: the resolver, the manifest against the source tree (every file exists, every lite plugin and pack is listed, each part imports only what it requires), and the generator. The generator tests build every part alone and check that its markers are in its bundle and that no marker of a part it does not require is.
- **Not in the choice.** The animator, video, ads and maps plugins are separate builds.
- **Known limit.** `generateExportableCss` (in the core script) writes the utility rules for `mud-appbar`, `mud-toolbar`, `mud-drawer` and `mud-tabs` as text, so the core script always contains those selectors. Only the stylesheet of an unselected part is guaranteed absent; the script check uses each part's own marker.

## Theme tokens

All colours are CSS variables on `:root` (`--mud-palette-primary`, `--mud-palette-surface`, `--mud-palette-text-primary`, …). Dark mode is `data-theme="dark"` on `<html>`. Change the theme at runtime with `updateTheme({ primary, secondary, borderRadius, isDark, numerals })` (`numerals`: the digits, see Languages), which persists to `localStorage` and raises a `mud-theme-changed` window event.

## Design tokens (`design-tokens.json`)

The editorial style tokens (`data-mb-*`: width, align, spacing, tone, size, level, aspect, columns, layout, foreground,
background, font, fontSize, rows), their values, the theme colors and fonts, and the scales behind them have **one
source**: [`design-tokens.json`](design-tokens.json), MudTail's `theme.json`. `npm run tokens`
(`scripts/design-tokens.mjs`) generates every copy:

- `src/styles/_design-tokens.scss`, the maps `_style-tokens.scss` and `_theme-tokens.scss` write their CSS from;
- `../DesignTokens/DesignTokens.g.cs`, the **`soft.square.net.DesignTokens`** NuGet package (source only: internal
  `StyleTable`, `ThemeColors`, `ThemeFonts`, `ThemeScale`, `ThemeTones`), which DynamicFields and the Content Designer use
  for their checks, their pickers and the AMP stylesheet instead of their own copies;
- the docs page `guides/design-tokens.md` (English and Arabic).

The generated files are committed. `npm run tokens:check` (CI, `npm test` too) fails when one is out of date. Colors are
theme tokens only: a color names a palette variable; its `static` value is the default light palette, for outputs
without the stylesheet (AMP).

## Using it with Tailwind

```css
@import "tailwindcss";
@import "mudtail/tailwind.css";
@source "../**/*.razor";
```

The preset adds `bg-primary`, `text-ink`, `text-ink-muted`, `border-line`, `bg-surface`, `rounded-mud` and so on, all following the live theme. It also points the `dark:` variant at `[data-theme="dark"]` rather than the OS setting.

If the page also loads unlayered CSS you don't control (the Blazor host's `app.css`, for example), import Tailwind without its preflight reset and put MudTail in a layer. `modules/client/Layouts.Default/node-app/src/framework/main.css` shows the setup.

## Languages (i18n)

MudTail translates its own UI: the data table, the dock, the lightbox, the ticker, password and theme toggles, autocomplete and dialogs. It also gives your app the same tools. English is built in, and Arabic ships in `src/locales/ar.js`, registered automatically.

```js
import { setLocale, t, addMessages, formatNumber, formatDate, onLocaleChange } from 'mudtail';

setLocale('ar', { persist: true });   // <html lang="ar" dir="rtl">; MudTail's texts switch; raises mud-locale-changed
t('datatable.filters');               // "عوامل التصفية"

addMessages('ar', {
  'cart.title': 'السلة',
  'cart.items': { zero: 'السلة فارغة', one: 'عنصر واحد', two: 'عنصران', few: '{count} عناصر', many: '{count} عنصرًا', other: '{count} عنصر' },
});
t('cart.items', { count: 3 }, '{count} items');   // "3 عناصر"; the last argument is the English default
formatNumber(1234.5);                              // in the active locale
formatDate('2026-11-10', { dateStyle: 'long' });
```

- **Lookup:** the exact locale (`ar-EG`), then its language (`ar`), then the fallback (`en`), then the default text, then the key.
- **Messages:** a string with `{placeholders}`, an object of plural forms chosen with `Intl.PluralRules` (Arabic uses all six: `zero`, `one`, `two`, `few`, `many`, `other`), or a function.
- **Direction:** `setLocale` sets `dir` from the language (Arabic, Hebrew, Persian, Urdu… are right-to-left), and the RTL support below follows it. For Arabic-script languages MudTail also switches to fonts with Arabic glyphs, and resets letter-spacing, which would break the joins between cursive letters.
- **Markup** (Razor too): `translateElement(root)` translates elements marked `data-i18n="key"` (text), `data-i18n-html="key"` (trusted markup), or `data-i18n-attr="placeholder:key;aria-label:key2"`, with `data-i18n-params='{"count":3}'`. The element's own English content is the default, so it still works without a catalog and switches back cleanly.
- **Digits (optional):** numbers, dates and `{count}` in messages are written with the browser's default digits for the language. For Arabic that means Western digits (1, 2, 3). To choose Arabic-Indic digits (١، ٢، ٣), pick them at start-up, at runtime, or in the theme:
  `setLocale('ar', { numerals: 'arab' })`, `setNumerals('arab')`, or `updateTheme({ numerals: 'arab' })` (saved with the theme).
  Values are `'auto'` (default), `'latn'` (1 2 3 always), `'arab'` (١ ٢ ٣ with the separators ٬ ٫) and `'arabext'` (۱ ۲ ۳, for Persian and Urdu).
  The digits apply to `formatNumber`, `formatDate`, `formatRelativeTime`, numbers passed to `t()` and MudTail's components (the data table, for example). The plural form is still chosen from the number.
  A change raises `mud-locale-changed` with `{ locale, dir, numerals }`, so re-render anything you formatted yourself. Related helpers: `getNumerals()`, `intlLocale()` (the locale tag to pass to your own `Intl` formatters, such as `ar-u-nu-arab`) and `localizeDigits(text)` (rewrites the digits in a ready-made string).
- **Other helpers:** `getLocale`, `preferredLocale` (the saved choice, else the browser language), `availableLocales`, `isRtlLocale`, `hasMessage` and `formatRelativeTime`.

**From Blazor:** pass the culture to `init`, for example `mud.InvokeVoidAsync("init", new { locale = CultureInfo.CurrentUICulture.Name })`, and add `numerals = "arab"` to that object for Arabic-Indic digits. MudTail then renders its own texts in that language and sets `lang` and `dir`. Use `observeLocale(dotNetRef)` to hear about changes. Your own Razor text stays with .NET localization (`IStringLocalizer`); `t` and `translateElement` are there for text built in JavaScript.

**Adding a language:** copy `src/locales/ar.js`, translate the values, and register it with `addMessages('<code>', pack)`.

**The demo** has a language switch in the app bar and on the public site. It covers every page in English and Arabic: the dashboard, docs, IDE, all 40 component pages and the public site. Its pages are English HTML templates, so `demo/i18n` uses a catalog keyed by the English source text. Rendered views are translated as they appear, whole sentences at a time when they contain inline markup, so Arabic word order stays natural. Code samples and editors are never touched. Values built in code (column titles, sample data, dates) are localized where they are built. The Theme Studio drawer has a **Digits** choice (Auto, Western, Arabic-Indic). The demo applies it to its static numbers too, but leaves codes such as "P99" alone. Run `__i18nMissing()` in the browser console to list any text on the current page that is still untranslated.

## Right-to-left (RTL)

The direction comes from `dir` on `<html>`. Set it with `setDirection('rtl', 'ar')`, which also raises a `mud-direction-changed` event. It is not saved with the theme, because it should follow the UI culture.

- The styles use logical properties (`inset-inline-start`, `border-inline-end`, `padding-inline`, …). Any offset that must flip is multiplied by `--mud-dir`, which is `1` in LTR and `-1` under `[dir="rtl"]`.
- `start` and `end` follow the writing direction. `left` and `right` always mean the physical side. This applies to drawer anchors, tab positions and tooltip positions (`toPhysicalSide()` resolves them). The rounded-corner classes have logical versions too: `mud-rounded-s` and `mud-rounded-e`.
- Toasts appear at the inline end (bottom-right in LTR, bottom-left in RTL).
- Use `[dir="rtl"]` in selectors, not `:dir(rtl)`. Lightning CSS (Vite's minifier) rewrites `:dir()` as a list of RTL languages, so it fails when `dir="rtl"` is set without a matching `lang`.

## Grid

The grid is 12 columns and built on logical properties, so it mirrors itself in RTL: `mud-container` (capped at `--mud-container-max`, 1280px), `mud-row`, `mud-col-{1..12}` and `mud-col-{sm|md|lg|xl}-{1..12}`.

## Forms

Form controls are markup and CSS, so Razor can render them and bind them with `@bind`. The demo's **Components ▸ Forms** pages show every one, with the markup to copy.

| Control | Markup |
| --- | --- |
| Field | `.mud-input-control` > `.mud-input-label` + `.mud-input-wrapper` > `.mud-input-slot`, plus an optional `.mud-input-helper-text`. States: `mud-input-error`, `mud-input-success`, `mud-input-wrapper--dense`; a disabled input greys the box. Adornments: `.mud-input-adornment-start / -end`. |
| Text area, number, date / time / colour, file | The same field, with `textarea` or `input[type=…]` as the `.mud-input-slot`. File inputs get a themed button. |
| Select | `.mud-input-wrapper--select` > `select.mud-input-slot` (also `multiple`). |
| Checkbox, radio, switch | `label.mud-checkbox`, `label.mud-radio`, `label.mud-switch`; group them in `fieldset.mud-choice-group` (`--column` for a column). |
| Slider | `.mud-slider-field` > `input.mud-slider` + `output`. |
| Password | Add `data-mud="password-toggle"` to the wrapper and a `.mud-input-toggle[data-mud-password-toggle]` button. |
| Input group | `.mud-input-group` joins `.mud-input-addon`, `.mud-input-wrapper` and `.mud-button-root` children into one control. |

Validation helpers: `validateEmail`, `evaluatePasswordStrength`, `validateNumericRange`, `formatCurrency`. They return `{ isValid, error }`, apart from the strength (`{ score, label, color, feedback }`) and the formatted string.

## Editorial components (news, sport, art)

These are **markup and CSS**, so any Razor component can render them without JS interop. The interactive parts are behaviours named in a `data-mud` attribute (next section). Each SCSS partial starts with the exact markup it expects, and `demo/site/main.js` renders all of them.

| Component | Classes | Partial |
| --- | --- | --- |
| Article card | `mud-article` with `--lead`, `--row` (media beside the text) and `--overlay` (text on the image); parts `__media`, `__body`, `__title`, `__excerpt`. The title link covers the whole card. | `_editorial.scss` |
| Kicker, meta line, badges | `mud-kicker`, `mud-meta`, `mud-badge`, `mud-badge--live` | `_editorial.scss` |
| Hero and card grids | `mud-hero-grid` (first child is the lead, 2×2), `mud-card-grid` (auto-fill, `--mud-card-min`), `mud-split` (main + aside, `--mud-split-aside`) | `_editorial.scss` |
| Sections and lists | `mud-section` with `__header` / `__title` / `__more`; `mud-article-list` (numbered "most read"); `mud-prose` (article body) | `_editorial.scss`, `_site.scss` |
| Breaking-news ticker | `mud-ticker` with `__label`, `__viewport`, `__track`, optional `__toggle`, and `data-mud="ticker"` | `_sports.scss` |
| Live score strip | `mud-score-strip mud-scroller` with `mud-score-chip[data-status=live\|ht\|ft\|upcoming]`, `mud-score`, `mud-crest`, and `data-mud="score-strip"` | `_sports.scss` |
| Match card | `mud-match[data-status]` with `__header`, `__teams`, `__team`, `__score` or `__kickoff`, `__events`, `__footer` | `_sports.scss` |
| League table | `mud-table-scroll` > `table.mud-league-table`; rows `data-zone="champions\|europe\|playoff\|relegation"`, `aria-current` for the followed team; `mud-form__result[data-result=W\|D\|L]`; `mud-zone-legend` | `_sports.scss` |
| Masonry gallery and lightbox | `mud-masonry` > `figure.mud-masonry__item` > `a[data-mud-lightbox-item]`, with `data-mud="lightbox"` on the gallery | `_gallery.scss` |
| Site shell | `mud-site`, `mud-skip-link`, `mud-reading-progress`, `mud-site-header`, `mud-topbar`, `mud-masthead`, `mud-logo`, `mud-icon-btn`, `mud-mega-nav` (`__list`, `__item`, `__link`, `__expander`, `__panel`, `__columns`, `__heading`, `__feature`), `mud-site-footer` | `_site.scss` |

Per-section look: set `--mud-accent` (kicker, rules, badges) and `--mud-font-headline` (for example a serif for arts) on any element, for example `<section style="--mud-accent:#16a34a">`.

## Loading and progress

**Which loading pattern to use:**

| Pattern | Use it for |
| --- | --- |
| Skeleton (`.mud-skeleton`) | The first load of a content area: article lists, cards, a profile. The layout doesn't jump when the content arrives. |
| Spinner (`.mud-spinner`, `-dots`, `-bars`, `-pulse`) | Short waits in a small place: a widget, a dropdown, a "load more" button. Bars suit live audio or a live match; pulse is a "live" beacon. |
| Overlay (`showLoading(element)`) | Refreshing content that is already on screen, such as a table or chart. It stays visible but dimmed. |
| Busy button (`setButtonLoading`) | While a form or action is sent. It stops a second click. |
| Page loader (`pageLoader`) | Moving between pages or lazy-loaded modules. |
| Progress bar or ring | Whenever the amount is known: uploads, steps, reading or match progress. |

```html
<span class="mud-spinner mud-tone-success" style="--mud-spinner-size: 48px; --mud-spinner-width: 6px" role="status"><span class="mud-sr-only">Loading…</span></span>

<div class="mud-progress" role="progressbar" aria-valuenow="42" aria-valuemin="0" aria-valuemax="100" style="--mud-progress-value: 42">
  <div class="mud-progress__track"><div class="mud-progress__bar"></div></div><span class="mud-progress__label">42%</span>
</div>

<div class="mud-donut mud-tone-warning" role="progressbar" aria-valuenow="68"
     style="--mud-progress-value: 68; --mud-progress-thickness: 10px; --mud-progress-border-width: 2px; --mud-progress-border-color: var(--mud-palette-warning)">
  <span class="mud-donut__label">68%</span>
</div>
```

```js
import { MudProgressCircular, MudProgressLinear, showLoading, setButtonLoading, pageLoader } from 'mudtail';

const ring = new MudProgressCircular({
  value: 62, size: 120, thickness: 12, color: 'primary', trackColor: '#e4e1fb',
  borderWidth: 2, borderColor: 'primary', linecap: 'round', sublabel: 'possession',
  thresholds: [{ from: 0, color: 'error' }, { from: 40, color: 'warning' }, { from: 75, color: 'success' }],
});
ring.setValue(80);   // also update({ … }), setIndeterminate(true)
```

- **Markup only (Razor):** every value, colour, size, line width and border is a custom property. Set `--mud-progress-value`, `-buffer`, `-color`, `-track`, `-height`, `-radius`, `-size`, `-thickness`, `-border-width`, `-border-color` and `-steps` in a `style` attribute that Blazor re-renders.
  - Modifiers: `--small`, `--large`, `--striped`, `--animated`, `--indeterminate`, `--steps`, `--stacked` (a caption row) and `--square`.
  - The `.mud-tone-*` classes colour both spinners and bars.
- **`MudProgressLinear` / `MudProgressCircular`:**
  - The label is written in the page's digits.
  - `thresholds` change the colour with the value.
  - The SVG ring has round or flat caps, a start angle, counter-clockwise fill, a border on both edges, a sub-label and an indeterminate state.
- **Accessibility:** `role="progressbar"` with `aria-valuenow`/`aria-valuetext` (left out while indeterminate), `role="status"` on spinners, and `aria-busy` on overlaid containers and busy buttons. Animations slow down or stop for `prefers-reduced-motion`.

## Stat hero card

The stat hero card is a "how we compare" block for the public site. An eyebrow, a headline and a lead sit over a card of horizontal bars. One bar is highlighted, with a gradient fill and a large value; the others are muted. The bars grow in when the card scrolls into view. Use it for page speed, reader trust, match statistics, ticket sales or exhibition visitors. The public-site demo has one under Sport.

```html
<section class="mud-stat-hero mud-stat-hero--dark" aria-labelledby="speed-title">
  <header class="mud-stat-hero__head">
    <p class="mud-stat-hero__eyebrow">Best-in-class speed</p>
    <h2 class="mud-stat-hero__title" id="speed-title">The fastest front page in the region</h2>
    <p class="mud-stat-hero__lead">…</p>
  </header>
  <figure class="mud-stat-card" data-mud="stat-bars">
    <figcaption class="mud-stat-card__caption">% of page visits that load in under two seconds</figcaption>
    <ol class="mud-stat-bars">
      <li class="mud-stat-bar is-highlight" style="--mud-stat-value: 71">
        <span class="mud-stat-bar__label">The Daily Mud</span>
        <span class="mud-stat-bar__track">
          <span class="mud-stat-bar__fill"><span class="mud-stat-bar__icon" aria-hidden="true">…svg…</span></span>
          <span class="mud-stat-bar__value">71%</span>
        </span>
      </li>
      <li class="mud-stat-bar" style="--mud-stat-value: 48">…</li>
    </ol>
    <p class="mud-stat-card__source"><a href="…">View the full dataset</a> · …</p>
  </figure>
</section>
```

- **Looks:**
  - `--dark` gives the deep navy look with a teal glow, whatever the page theme. Without it, the card follows the theme, light or dark.
  - `.mud-stat-card--compact` is a smaller card for articles and sidebars.
  - Labels share one column, as wide as the longest label, so the tracks line up. On phones, each label sits above its bar.
- **Custom properties:** `--mud-stat-value`, `--mud-stat-max` (default 100), `--mud-stat-from` / `--mud-stat-to` (the highlight gradient; can be set per bar), `--mud-stat-fill` (the other bars) and `--mud-stat-label-width`.
- **Animation:** `data-mud="stat-bars"` grows the bars in. It only animates `--mud-stat-progress`, so Blazor keeps owning the markup. Without it, or with reduced motion, bars are simply full.
- **From JavaScript:** `createStatCard({ eyebrow, title, lead, caption, items: [{ label, value, icon, highlight, from, to, fill }], max, format, sort, dark, compact, source })` builds the same markup. Values are written in the page's digits. From Blazor, use `create("statCard", host, options)`, or write the markup in Razor and use `behavior("stat-bars", element)`.
- **Right-to-left:** it mirrors, and the gradient flips with it.

## Behaviours (`data-mud`)

Call `autoInit(document.body)` once. In Blazor, the Default layout's `module.js` already does this. It attaches a behaviour to every element whose `data-mud` names one (several can be listed, space-separated). It keeps watching the DOM, so elements Blazor renders later are attached and elements Blazor removes are disposed. It returns `{ refresh, dispose }`.

| `data-mud` | What it does |
| --- | --- |
| `ticker` | GSAP marquee, at `data-speed` px/s (default 70). Pauses on hover or focus. `__toggle` pauses it permanently. Runs the other way in RTL. Rebuilds when the headlines or the size change. |
| `score-strip` | When a `.mud-score` inside it changes text (Blazor re-rendered a new score), it flashes and pops the score. Works on match cards too. |
| `lightbox` | Clicking a `[data-mud-lightbox-item]` link opens a full-screen viewer. Esc closes it; arrow keys browse (mirrored in RTL); swipe works; focus is trapped inside and restored on close. Captions are inserted as plain text. `openLightbox(items, index)` opens it directly. |
| `mega-nav` | Panels open on hover (desktop mouse) or with the expander button. Esc, clicking outside or following a link closes them. Below 1024px the nav sits behind any `[data-mud-nav-toggle][aria-controls=<nav id>]` button and the panels act as an accordion. |
| `reading-progress` | Scales the bar with scroll progress through `data-target` (re-queried, so it follows route changes), or through the whole page. |
| `theme-toggle` | Toggles dark mode and keeps `aria-pressed` in sync. |
| `password-toggle` | On a `.mud-input-wrapper`: its `[data-mud-password-toggle]` button shows or hides the password. The field is hidden again when the behaviour is disposed. |
| `stat-bars` | On a `.mud-stat-card`: its `.mud-stat-bar` rows grow in, one after another, when the card scrolls into view. Only `--mud-stat-progress` is animated, so the markup stays Blazor's. Bars are full without it or with reduced motion. |

Scroll reveal uses its own attributes: `data-mud-reveal="fade-up|fade|zoom|slide-start|slide-end"`, plus optionally `data-mud-reveal-stagger="0.08"` (animate the children in turn) and `data-mud-reveal-delay`. Content is hidden only once the script is running, and never with `prefers-reduced-motion`. The ticker also stops (and becomes a scrollable strip) under reduced motion.

**Rules for Blazor markup:** behaviours never add or remove children of elements Blazor renders. They only set styles and the attributes they own (`aria-expanded`, `aria-pressed`, `data-open`, `data-state`, `data-enhanced`, `data-mud-revealed`), and they put their own overlays on `<body>`. Don't render those attributes from Razor. Add your own behaviour with `registerBehavior(name, element => ({ dispose() {} }))`.

## Data table (MudDataTable)

`MudDataTable` does global search, column filters, multi-column sorting (Shift+click a header), paging and selection, over rows in the browser or from an API. It is accessible (a real `<table>` with `aria-sort`, a live result count and a keyboard-operable pager), mirrors in RTL, follows the theme, and turns rows into labelled cards on phones. The demo page **Components ▸ Data table** shows both modes.

```js
import { MudDataTable } from 'mudtail';

const table = new MudDataTable({
  caption: 'Articles',
  columns: [
    { key: 'title', field: 'Title', title: 'Title' },                                  // text: searched by the keyword
    { key: 'section', field: 'Section', title: 'Section', type: 'enum', options: ['News', 'Sport'] },
    { key: 'views', field: 'Views', title: 'Views', type: 'number', format: 'integer' },
    { key: 'publishedOnUtc', field: 'PublishedOnUtc', title: 'Published', type: 'date' },
  ],
  data: rows,                                   // client side, or:
  // server: { url: '/api/v1/articles' },       // server side: GET ?Keyword=…&Filters=Views|gte|1000 → PagedResponse<T>
});
host.appendChild(table.getElement());
```

**One query, both modes.** The query is `{ keyword, searchFields, filters: [{ field, op, value }], orderBy: ['Views desc'], pageNumber, pageSize }`. In client mode `applyQuery` evaluates it in the browser. In server mode `toPaginationFilterParams` sends it as the query string that `[AsParameters] PaginationFilter` binds. The rules are the same on both sides, and both test suites (`src/datatable/query.test.js` and the .NET check) use the same rows and expectations:
- **Keyword**: case-insensitive "contains" over the text columns.
- **Filters**: all of them must match, and text comparisons ignore case.
- **Unknown or invalid input** is ignored rather than rejected.

**Ardalis specifications (.NET).** `PaginationFilter` (Core) now has `Filters`: `Field|op|value` strings. `Query.SearchBy(filter)` applies the keyword and the column filters, so every specification built on `EntitiesByPaginationFilterSpec` filters by column without changes.
- **Operators**: `eq`, `neq`, `contains`, `startswith`, `endswith`, `gt`, `gte`, `lt`, `lte`, `in` (comma list), `isnull` and `notnull`.
- **Safety**: only real, readable, mapped scalar properties are used. Values are converted to the property's type (enums by name, dates as UTC) and sent as SQL parameters.
- **Sensitive columns**: `filter.RestrictTo(fields)` also drops filters on any column outside the list.

```csharp
group.MapGet("/", async ([AsParameters] PaginationFilter filter, ISender sender, CancellationToken ct) => …)
     .Produces<PagedResponse<ArticleDto>>();

var filter = q.Filter.RestrictTo("Title", "Section", "Views", "PublishedOnUtc");
return articles.PaginatedListAsync(new ArticlesByPaginationFilterSpec(filter), filter, ct);
```

**From Blazor**, use `create("datatable", host, options, dotNetRef)` with `serverSide: true`. Each page raises `OnMudEvent("query", { requestId, query, filter })`, where `filter` is a ready PaginationFilter. Call your API with the app's authorised client, then answer with `setPage(requestId, items, totalCount)` or `failPage(requestId, message)`. Without a message, the table shows its own text in the page's language. Answers to queries that were replaced in the meantime are ignored. The other events are `rowclick` and `selection`. `MudTailDataTable` (ModularBlazor.Abstractions) does all this for you: give it `ServerData`.

### Create, edit and delete

`create: true` adds a **New** button. `actions` adds an actions column. Both open a **MudEditForm** in a dialog.

```js
const table = new MudDataTable({
  columns, data: articles,
  create: true,
  actions: ['edit', 'delete',
    { id: 'feature', label: 'Feature', icon: 'star', color: 'warning', show: (row) => !row.featured,
      onClick: (row, table) => table.updateRow({ ...row, featured: true }) }],
  actionsDisplay: 'icons',                      // 'icons' | 'buttons' | 'menu'
  editor: { fields: [{ key: 'title', label: 'Title', required: true, maxLength: 120, span: 2 }, …] },
  onCreate: (model) => api.create(model),       // the saved row, or { errors: { title: 'Already used' } }
  onUpdate: (model, row) => api.update(row.id, model),
  onDelete: (row) => api.remove(row.id),
});
```

- **The form's fields** default to one per column, typed by the column (enum → select, boolean → switch, date → date). Leave a column out with `editable: false`, or refine its field with `required` and `editor: { … }`. Alternatively, give the whole list in `editor.fields`.
- **Saving:**
  - The `on…` hooks may be async.
  - Returning `{ errors }` or throwing keeps the dialog open, with each message under its field.
  - Without hooks, client mode edits its own rows. Server mode with `server.url` calls `POST {url}`, `PUT {url}/{key}` and `DELETE {url}/{key}`, and a 400 `ValidationProblemDetails` becomes field errors.
- **Delete** asks first. Set `confirmDelete: false` to skip it, or pass a function that returns the question.
- **Extra actions** take these options:
  - `show(row)` and `disabled(row)` decide where the action appears and when it is greyed out.
  - Each has its own `onClick(row, table)`, or falls back to `onAction(id, row)`.
  - In menu mode they share one ⋮ menu per row, which supports arrow keys, Home/End and Escape.
- **A custom column** doesn't need the actions column. Any element in a cell with `data-dt-action="edit"`, `"delete"` or your own id runs that action on its row. Icon buttons from `render(value, row, table)`, or Razor markup, work with no event wiring.
- **From code:** `openCreate(defaults)`, `openEdit(row | key)`, `deleteRow(row | key)` and `runAction(id, row | key)`. In client mode, `addRow`, `updateRow` and `removeRow` change rows without a form. `onRowsChange({ type, row, key })` is called after each change.
- **From Blazor:** with the default `crud: 'dotnet'`, the table raises `create`, `update` or `delete` with a `requestId`. Answer with `completeEdit(requestId, savedRow)`, or with `failEdit(requestId, message, errors)` to keep the form open. A ValidationProblemDetails `Errors` dictionary can be passed as it is. Custom actions raise `action` (`{ action, key, row }`). Use `crud: 'rest'` or `crud: 'client'` for the other modes.

### MudEditForm

MudEditForm is a form built from field definitions and bound to a copy of a model, like Blazor's `EditForm` with DataAnnotations.

- **Rules:** `required`, `min`/`max`, `minLength`/`maxLength`, `pattern`, the `email`/`url` formats, and your own `validate(value, model)`.
- **When it validates:** a field is checked after you leave it. After the first submit, fields are checked as you type.
- **Accessibility:** errors are linked to their fields with `aria-invalid` and `aria-describedby`, and a summary appears on submit.
- **Field types:** text, textarea, number, email, url, tel, password, date, datetime-local, time, color, select, radio, checkbox, switch and hidden.
- **Submitting:** `onSubmit(model)` may be async. While it runs, the submit button shows its busy state. Server errors can be returned as `{ errors }` or set with `setErrors(errors, message)`.

`openEditDialog(options)` shows the form in a dialog and resolves with the saved model, or `null` if it was cancelled. `confirmDialog({ title, message, confirmText, color })` resolves `true` or `false`. All of its texts are translated, including Arabic.

## Tree view (MudTreeView)

`MudTreeView` is a tree with levels that the reader can reorder. It's suited to site sections, menus, categories, running orders and playlists.

```js
import { MudTreeView } from 'mudtail';

const tree = new MudTreeView({
  label: 'Site sections',
  nodes: [
    { id: 'news', label: 'News', icon: 'news', expanded: true, badge: 128, children: [
      { id: 'world', label: 'World' }, { id: 'local', label: 'Local', children: [{ id: 'harbour', label: 'Harbour district' }] } ] },
    { id: 'sport', label: 'Sport', icon: 'trophy', children: [{ id: 'football', label: 'Football' }] },
    { id: 'about', label: 'About us', draggable: false, droppable: false },
  ],
  dragMode: 'any',                       // 'any' | 'level' | 'siblings' | 'none'
  onMove: ({ node, from, to, source }) => api.move(node.id, to.parentId, to.index),
});
host.appendChild(tree.getElement());
```

**Reordering:**
- **Move up / move down buttons:** each node has them. They move the node among its siblings on the same level, and are disabled at the ends. From the keyboard, Alt+↑ and Alt+↓ do the same.
- **Drag and drop:** works with a mouse on the whole row, or with a pen or touch on the grip, so the page still scrolls under a finger.
  - A line shows where the node will land, at the target's level.
  - Dropping on the middle of a row puts the node *inside* it. A collapsed node opens if you hold the drag over it.
  - Esc cancels. The page auto-scrolls near its edges.
- **`dragMode` limits where a node can go:**
  - `any`: before, after or inside any node.
  - `level`: anywhere at the same depth.
  - `siblings`: only within its own parent, the same rule as the buttons.
  - `none`: buttons only.
- **More limits:** `maxDepth`, `canDrop(node, target, position)`, and per-node `draggable: false` / `droppable: false`. A node can never be dropped into its own branch.

**Feedback:** rows slide to their new places, and the moved node flashes once. Both are skipped with reduced motion. Every move is announced to screen readers ("World moved to position 2 of 4 in News").

**Accessibility:** it follows the WAI-ARIA tree pattern.
- Roving focus and `aria-level` / `aria-setsize` / `aria-posinset`.
- ↑ ↓ Home End move between nodes. → ← open and close nodes, mirrored in right-to-left.
- Enter selects, `*` opens all siblings, and typing a letter jumps to the next node starting with it.

**From code:** `moveUp`, `moveDown`, `move(id, parentId, index)`, `addNode`, `removeNode`, `updateNode`, `select`, `toggle`, `expandAll`, `collapseAll`, `getData` (the tree in its current order, with your own fields kept) and `setData`.

**From Blazor:** `create("tree", host, options, dotNetRef)`. It raises `move` with `{ id, from: { parentId, index }, to: { parentId, index }, source }`, and `change` with the whole tree, so you can save a single move or the full order.

## Image editor (MudImageEditor)

`MudImageEditor` is a Photoshop-style editor that runs entirely in the browser.

```js
import { MudImageEditor } from 'mudtail';

const editor = new MudImageEditor({
  src: '/media/harbour.jpg',                      // URL (CORS-enabled), File, Blob or <img>
  format: 'webp', quality: 0.86,
  sizes: [
    { name: 'thumbnail', width: 160, height: 160, fit: 'cover' },
    { name: 'article', width: 1200, fit: 'width' },
    { name: 'hero', width: 1920, height: 1080, fit: 'cover' },
  ],
  upload: { url: '/api/v1/media/images', mode: 'multipart' },   // or mode: 'stream'
});
host.appendChild(editor.getElement());
```

**Features:**
- **Opening an image:** the Open button, drag and drop, or pasting.
- **Tools:**
  - **Move / zoom:** wheel, pinch, + / −, fit, 100 %, and Space+drag pans with any tool.
  - **Crop:** free or a fixed ratio (original, 1:1, 4:3, 3:2, 16:9, 21:9, 4:5, 3:4, 9:16), with eight handles, rule of thirds and a size label.
  - **Drawing:** brush, highlighter, text (with font, size and bold), rectangle, ellipse and arrow.
  - **Eyedropper:** picks a colour from the image for the drawing tools.
- **Transform:** rotate 90°, straighten (±45°), flip horizontally or vertically, and a background colour for straightened corners. Any crop and drawings follow every transform.
- **Adjustments:**
  - Light: exposure, brightness, contrast, highlights, shadows.
  - Colour: temperature, tint, saturation, vibrance, hue.
  - Effects: vignette, grain, sharpen, blur, black and white, sepia, invert.
  - 12 filter presets (Vivid, Warm, Noir, Vintage, Newsprint…), each with a live thumbnail.
- **Checking and undoing:** a histogram, before/after (hold **Compare**), and up to 60 steps of undo/redo.
- **Non-destructive editing:** the edit is a plain object (`getState()` / `setState()`). The preview is rendered at up to 1,600 px; exports always use full resolution.
- **Output:**
  - A resize with linked width and height for the edited image.
  - Any number of output sizes, made from the full-resolution crop, never from the resized image. Fit modes: `cover` (crop to fill), `contain`, `width`, `height`, `inside` (never upscale) and `fill`.
  - WebP, JPEG (flattened on the background colour) or PNG. AVIF works only where the browser can encode it; otherwise the browser falls back to PNG.
  - High-quality downscaling in halving steps, a list of the created files with download buttons, and a progress bar while uploading.
- **Upload modes:**
  - `multipart` sends every size in one `multipart/form-data` request (field `files`), plus a `meta` JSON part (name, width, height, type, size) and a `recipe` JSON part (see Recipes below).
  - `stream` sends one request per size. The body is the image bytes (`Content-Type: image/webp`), with `X-File-Name`, `X-Image-Size`, `X-Image-Width` and `X-Image-Height` headers, and `{name}` in the URL is replaced with the size's name. On the server, read `Request.Body` directly; the image is never buffered. The recipe goes to `upload.recipeUrl` as JSON, with `upload.method`.
  - `includeOriginal: true` also sends the untouched original, the exact bytes that were opened (not the edited full-size image, which is the `original` size). Multipart adds it as an `original` file part. Stream mode sends it first, to `upload.originalUrl`, with `Content-Type` and `X-File-Name`. The upload fails if the original's bytes could not be read, for example an image from another site without CORS. It is off by default.
  - Use `onSave(files)` instead to save in your own way.
- **Saving to a server, an example:** the `Media` module of the old API host (since removed) implemented both modes like this:

  ```js
  // multipart: one request
  upload: { url: '/api/v1/media/images', mode: 'multipart', includeOriginal: true, headers: { Authorization: `Bearer ${token}` } }

  // stream: you pick the image's id; the first request to a new id creates the image
  const id = crypto.randomUUID();
  upload: {
    mode: 'stream', includeOriginal: true, headers: { Authorization: `Bearer ${token}` },
    url: `/api/v1/media/images/${id}/variants/{name}`,
    originalUrl: `/api/v1/media/images/${id}/original`,
    recipeUrl: `/api/v1/media/images/${id}/recipe`,      // PUT or POST
  }
  ```

  `GET /api/v1/media/images/{id}` returns the variants (with download URLs) and the recipe; `GET …/{id}/recipe` returns the recipe exactly as it was stored, and `GET …/{id}/original` the original, ready for `renderRecipe`.
- **Keyboard:** V C B H T U O A I pick the tools, Ctrl+Z / Ctrl+Y undo and redo, Enter / Esc apply or cancel a crop, and [ ] change the brush size.
- **Languages and layout:** every text is translated, including Arabic, and the layout mirrors in RTL. On narrow screens the tools move into a row and the panel goes below the canvas.

**From code:** `crop(rect | '16:9')`, `rotate(±1)`, `flip('h' | 'v')`, `straighten(deg)`, `adjust({ contrast: 15 })`, `applyPreset('warm')`, `resize({ width })`, `exportImage({ format, quality })` (resolves to a Blob), `exportSizes()`, `upload()` and `download(name)`. The pure pipeline (`applyAdjustments`, `fitSize`, `histogram`, `centeredCrop`, …) is exported too, for server-side-style processing in the browser.

**From Blazor:** `create("imageEditor", host, options, dotNetRef)`. The bytes come back to .NET as a stream:

```csharp
await using var js = await _editor.InvokeAsync<IJSStreamReference>("getFile", "thumbnail");   // or ("exportImage", "jpeg", 0.9)
await using var stream = await js.OpenReadStreamAsync(maxAllowedSize: 20_000_000);
await Http.PostAsync("api/v1/media/images/thumbnail", new StreamContent(stream));
```

With `saveWith: "dotnet"`, the Save button raises `save` with `{ files, recipe }` instead of uploading, so your component stores the files with its own authorised `HttpClient`.

### Recipes: regenerate the exported files later

A recipe is plain JSON with everything needed to turn the original into the exported files again. Store it in the database next to the untouched original. Replaying it on that original gives the same files, byte for byte; the demo page checks this.

```json
{
  "type": "mudtail.image-recipe", "version": 1, "createdAt": "2026-11-10T09:30:00.000Z",
  "source": { "name": "harbour", "width": 2400, "height": 1600, "type": "image/jpeg", "bytes": 482113, "sha256": "…" },
  "pipeline": ["rotate", "flip", "straighten", "background", "blur", "adjust", "annotate", "crop", "resize", "sizes", "encode"],
  "edit": { "quarter": 0, "angle": 0, "flipH": false, "flipV": false, "background": null, "adjust": { "contrast": 15 },
            "preset": "custom", "annotations": [], "crop": { "x": 0, "y": 150, "width": 2400, "height": 1350 }, "resize": { "width": 1600 } },
  "output": { "format": "webp", "quality": 0.86, "includeOriginal": true, "fileName": "harbour",
              "sizes": [{ "name": "thumbnail", "width": 160, "height": 160, "fit": "cover" }] },
  "files": [{ "name": "thumbnail", "fileName": "harbour-thumbnail.webp", "width": 160, "height": 160, "type": "image/webp", "bytes": 5120 }]
}
```

- **Getting a recipe:**
  - `editor.getRecipe()` returns it.
  - Every upload carries it: multipart sends a `recipe` part, stream mode sends it to `upload.recipeUrl`, and `onSave(files, editor, recipe)` and `onExport(files, recipe)` receive it.
  - The Export panel can copy it, download it as `.json`, load it from a file, or show it and apply a pasted one.
- **Regenerating:**
  - `renderRecipe(original, recipe, { verify, sizes })` resolves to `{ files, recipe, warnings }`, without the editor's UI. It uses the same rendering function as the editor's export, which is why the files match.
  - It can render only some sizes, for example a new size added to every stored image.
  - `editor.applyRecipe(recipe)` reopens the edit for more changes, as one undoable step.
- **Checks:**
  - **Coordinates:** crop and drawings are in pixels of the full-size original after rotation.
  - **Same original:** the original's SHA-256 is checked when it can be read; it can't be when the image comes from another site without CORS.
  - **Higher-resolution master** (same proportions): coordinates, stroke widths and blur are scaled, and the warning is `different-resolution`.
  - **Other warnings:** `different-file` and `different-proportions`. With `verify: 'strict'` a different file is refused (`RecipeError`).
- **Safe to store and replay:** `normalizeRecipe` validates every value. It clamps numbers to their ranges, drops unknown fields and shapes, and only accepts plain colours and safe font names. A recipe read back from the database can't inject anything.
- **Versioning:** each recipe records its `version`. A newer recipe than this MudTail understands is refused rather than half-applied.
- **Same output, same environment:** the files match when rendered by the same MudTail in the same browser engine. Another engine can differ by a few bytes in its WebP or JPEG encoder or in text antialiasing, while the pixels look the same.
- **Where regeneration runs:** in the browser or in Blazor WebAssembly. From Blazor, call `renderRecipe(originalUrl, recipeJson)` and then `getFile(name)` for each file, as a stream.

## IDE docking layout (MudDock)

`MudDock` is a Visual Studio–style workspace: tab groups in recursive row and column splits, drag-and-drop docking, splitters, maximize, auto-hide edge strips with flyouts, and a saved layout. It ports VsDock from the "Blazor WASM Web IDE Dock Panel Layout" project. The rules are the same (`DockModel` is a straight port of its `DockService`, covered by `src/dock/model.test.js`), and the styling comes from MudTail tokens, so it follows light and dark mode and the live palette, and mirrors in RTL.

```js
import { MudDock } from 'mudtail';

const dock = new MudDock({
  storageKey: 'my-app.layout',                 // optional: save / restore the layout in localStorage
  definitions: [
    { key: 'explorer', title: 'Explorer', icon: '<svg…>', render: (panel, ctx) => element },
    { key: 'editor', title: 'Untitled', allowMultiple: true, document: true,
      render: (panel, ctx) => ({ element, dispose() {} }) },
  ],
  defaultLayout: (m) => ({
    root: m.newSplit('row', [m.newGroup([m.createPanel('explorer')]), m.newGroup([m.createPanel('editor', 'a.js')], { weight: 3 })]),
    left: [], right: [],                        // blocks that start auto-hidden in the edge strips
  }),
});
container.appendChild(dock.getElement());      // give the container a height
dock.model.openDocument('editor', 'b.js', { file: 'b.js' });
dock.dispose();
```

- **Rendering is keyed.** Each split, group and panel element is created once and cached by id. A change only moves the DOM nodes whose place changed, so panel content (text, scroll, focus) is never rebuilt when you switch tabs, dock or resize. `ctx.setState(name, value)` stores a string in `panel.state`; it is saved with the layout and survives moves.
- **Docking.** Drop a tab or a whole block (drag the empty part of the tab bar) on the centre of a block to merge it as a tab, on an edge to split, on the tab strip to re-order, or on the outer edge of the workspace to dock around everything.
- **Blocks.** Use ⋯ or right-click the tab bar to add panels, add blocks, move the tabs to the bottom, maximize (or double-click the tab bar; Esc restores), auto-hide, or close the block. Only outer side columns without `document` panels can auto-hide. Their tabs then sit in an edge strip and open as a resizable flyout on hover; the pin docks them back.
- **Narrow blocks.** Tabs keep their size. The ones that don't fit beside the active tab go to a "»" button after the strip, which shows how many are hidden and lists them. Picking one makes it the active tab, so it moves into the strip. The strip fits itself again whenever the block is resized.
- **Keyboard.** Arrow keys, Home and End move between tabs (mirrored in RTL); Delete closes a tab; middle-click also closes one. The menus follow the same keys.
- **Touch and pen.** A mouse uses native drag and drop. A finger or pen drags tabs and block handles with the dock's own gesture: past 8 px a label follows the finger, and the same drop overlay shows where it will land. A tap still just selects the tab. Splitters and flyout widths work with any pointer.
- **Declared layouts.** `DockModel.layoutFrom(saved)` turns a saved layout (the object or JSON that `serialize()` produces) into a `defaultLayout`, so an arrangement can be written as data.
- **Model API** (`dock.model`): `addPanel`, `addBlock`, `show`, `openDocument`, `moveTo`, `close`, `closeGroup`, `activate`, `toggleMaximize`, `autoHide`, `pin`, `resize`, `toggleTabsPosition`, `resetLayout`, `serialize`, `load`, and `on('change', …)`. Use `dock.clearSaved()` to forget the stored layout.

The demo's **VS 2026 Dock** view (`demo/views/VSDockLayout.js`) is the full example: VsDock's shell (menus, toolbar, status bar) and working panels.

### MudDock from Blazor

Each panel is a Blazor component that the dock mounts with Blazor's [JS root components](https://learn.microsoft.com/aspnet/core/blazor/components/js-spa-frameworks#render-razor-components-from-javascript). Blazor owns each panel's DOM, and the dock never moves markup that Blazor rendered.

```csharp
// Program.cs: register every panel component under a name
builder.RootComponents.RegisterForJavaScript<ExplorerPanel>("app-explorer");
builder.RootComponents.RegisterForJavaScript<EditorPanel>("app-editor");

// ExplorerPanel.razor / EditorPanel.razor receive:
[Parameter] public string PanelId { get; set; } = "";
[Parameter] public string PanelKey { get; set; } = "";
[Parameter] public string Title { get; set; } = "";
```

```csharp
_dock = await mud.InvokeAsync<IJSObjectReference>("create", "dock", hostElement, new
{
    storageKey = "my-app.layout",
    layout = savedOrDefaultLayout,        // the shape serialize() produces (object or JSON string)
    definitions = new object[]
    {
        new { key = "explorer", title = "Explorer", component = "app-explorer" },
        new { key = "editor", title = "Untitled", allowMultiple = true, document = true, component = "app-editor" },
    },
}, DotNetObjectReference.Create(this));   // OnMudEvent("layout", json) after every change

var panelId = await _dock.InvokeAsync<string>("openDocument", "editor", "Program.cs", new { file = "Program.cs" });
await _dock.InvokeVoidAsync("dispose");   // in DisposeAsync: also disposes the panel components
```

The handle's methods are `addPanel(key, groupId?, zone?)`, `show`, `openDocument`, `close`, `activate`, `getPanelState`, `setPanelState`, `resetLayout`, `clearSaved`, `serialize`, `load` and `dispose`.

## Content Designer packs

Three packs serve the Content Designer (and anything else that needs them). Users who never open a designer never
download them: each is a chunk and a stylesheet, loaded by `create('canvas' | 'monaco', …)` or `load(area)`. The
showcase has a page for each: **Design canvas**, **Code editor** and **Style tokens**.

### Design canvas (MudCanvas, pack `designer`)

A port of VsDock's post designer (`post-designer.js`). A page in a device frame: Mobile 375, Tablet 768, Desktop
1280, AMP 375. It has:
- a selection box with the block's type, and drop markers: a bar before or after a block, or the whole container for
  "inside";
- a span handle on the block's inline end (it snaps to the parent grid's columns) and a height handle for
  `data-can-h` blocks;
- in-place plain-text editing (double-click), zoom 25–300 % (Ctrl+wheel around the pointer, Ctrl + = / − / 0) and
  panning with the middle button;
- keys: Alt+↑ / Alt+↓ move the selection, Delete removes it, Escape clears it, Ctrl+Z / Ctrl+Y / Ctrl+D.

**RTL.** The frame carries the page's own direction (`dir`, `lang`), apart from the app's. In RTL the right edge of a
block means "before", and the span handle sits on the left and widens to the left.

**One call per gesture.** Hit-testing, markers and live previews happen in JavaScript while the pointer moves. The host
hears the result once: `select`, `drop`, `resize`, `edit`, `move`, `delete`, `command`, `zoom`. It owns the model and
re-renders; the canvas redraws its overlay when the DOM changes.

```js
const canvas = new MudCanvas({ device: 'tablet', zoom: 80, dir: 'rtl', lang: 'ar', onGesture: (name, payload) => apply(name, payload) });
host.appendChild(canvas.getElement());
canvas.content.replaceChildren(render(model));   // blocks: data-block-id, data-block-type, data-container, data-empty,
                                                 // data-has-text, data-can-h, draggable="true" (VsDock's PostBlockNode)
```

Toolbox items anywhere on the page are `[data-block-new="<key>"][draggable="true"]`. The pure rules (drop position,
span snapping, zoom steps, the key map) are in `src/designer/geometry.js`, tested by `geometry.test.js`.

From Blazor, `create('canvas', host, options, dotNetRef)` does one of two things:
- it mounts a JS root component in the frame (`component`);
- or, with `adopt: true`, it decorates markup that Blazor rendered itself.

Every gesture is one `OnMudEvent(name, payload)`. The handle has `setDevice`, `setZoom`, `zoomIn`, `zoomOut`,
`resetZoom`, `setDirection`, `setShowHidden`, `select`, `reveal`, `refresh`, `setParameters` and `dispose`.

### Code editor (MudMonaco, pack `monaco`)

The Monaco editor, self-hosted: no CDN. `src/monaco/runtime.js` imports Monaco's ES modules:
- `editor.main` without the TypeScript service;
- JSON, HTML and CSS with their language services;
- colouring for a short list of other languages.

In the Blazor build that file is a chunk of its own, and Monaco's workers are `dist/monaco/*.worker.js`.
- **Fallback.** The editor starts as a textarea, so typing works at once. It stays one when Monaco can't load, or
  with `monaco: false`.
- **Picker and modes.** A language picker (`languages`: true, a list, or false) and read-only mode (`readOnly`).
- **JSON Schema.** `schema` (or `setSchema`) validates the editor's JSON against a JSON Schema, such as the ones
  DynamicFields exports. `getProblems()` lists the markers.
- **Theme.** Colours come from the palette and follow light and dark mode.

```js
const editor = new MudMonaco({ value, language: 'json', schema, readOnly: false, onChange: (text) => save(text) });
host.appendChild(editor.getElement());
await editor.ready;   // true: Monaco runs; false: the textarea stayed
```

- **Workers.** `setMonacoBase(url)` (Blazor module) or `setMonacoWorkerBase(url)` says where the workers are.
  - On another origin (the WebApi), each worker starts from a same-origin blob that imports it. So the files need CORS,
    like the chunks.
  - Without a base, workers are left to the bundler (`new URL(…, import.meta.url)`), as in the demo.
- **Stylesheet.** The stylesheets Monaco's modules import are dropped from the Blazor build. The `monaco` pack carries
  Monaco's `editor.main.css` instead.
- **Blazor.** `create('monaco', host, options, dotNetRef)` raises `OnMudEvent("change" | "language" | "ready", …)`.
  The handle has `getValue`, `setValue`, `setLanguage`, `setReadOnly`, `setSchema`, `getProblems`, `format`, `focus`, `select(start, end)` (selects a character range and scrolls to it)
  and `dispose`.

### Diff editor (MudMonacoDiff, pack `monaco`)

Monaco's diff editor, in the same chunk and theme: side by side or inline, a toolbar (view switch, previous / next
change, count), labels over the panes, and a plain unified diff until Monaco runs (and for good when it can't).
The panes are always left-to-right: Monaco has limited RTL support, so the diff is for JSON and raw text.

```js
const diff = new MudMonacoDiff({ original, modified, language: 'json', originalLabel: 'v3', modifiedLabel: 'v4' });
host.appendChild(diff.getElement());
diff.setInline(true); diff.next(); diff.getChanges();
```

From Blazor, `create('monacoDiff', host, options, dotNetRef)` raises `OnMudEvent("ready" | "change" | "diff", …)`;
`MudTailDiffEditor` (ModularBlazor.Abstractions) wraps it.

### Rich text (MudRichText, area and pack `richtext`)

The platform's one rich text editor, on ProseMirror (MIT; about 73 kB gzipped, in its own chunk). It edits the
sanitized HTML rich text values are stored as, limited to Content's tag set, in the caller's level (E1b's rights):

| Level | Toolbar and keys | Tags written |
| --- | --- | --- |
| `basic` | bold, italic, underline (Ctrl+U), line breaks (Shift+Enter) | `p br strong em u` |
| `full` | also link (Ctrl+K), H2–H4, bulleted / numbered lists, quote | also `a[href] h2 h3 h4 ul ol li blockquote` |
| `none` | read only | — |

- **What it reads.** HTML is parsed through an inert document; anything outside the schema (spans, styles, images,
  scripts, …) is dropped and its text kept; a link keeps only a safe `href` (http(s), mailto, a site path, a fragment).
- **Basic.** Headings, lists, quotes and links already in the value stay as they are: a change that would alter them
  is refused with a message (the client port of Content's `RichTextHtml.Formatting`), and pasted formatting comes in
  as paragraphs with bold, italic and underline only. The server's sanitizer stays the security boundary.
- **Keyboard and direction.** Alt+F10 moves to the toolbar (roving focus, arrows mirrored in RTL, Escape back);
  each block has `dir="auto"`, so Arabic and English paragraphs each take their own direction.

```js
const editor = new MudRichText({ value, level: 'full', ariaLabel: 'Body', onChange: (html) => save(html) });
host.appendChild(editor.getElement());
editor.setLevel('basic'); editor.getValue();
```

From Blazor, `create('richText', host, options, dotNetRef)` raises `OnMudEvent("change", html)`;
`MudTailRichText` (ModularBlazor.Abstractions) wraps it with `@bind-Value` and `Level`.

#### As a plugin

The same editor is also the `richtext` plugin (`src/richtext/plugin.js`, built to `dist/mudtail.richtext.js`). Its file,
with ProseMirror and its styles inside, is downloaded only when a page loads it, and it takes texts and icons from the
page's MudTail, so it follows the locale.

```js
const { default: richtext } = await import('mudtail/richtext');   // or loadPlugin('./mudtail.richtext.js')
use(richtext);
const editor = createComponent('rich-text', host, { value, images: true }, { change: (html) => save(html) });
```

- **Component** `rich-text` (Blazor: `create('rich-text', …)`), with the options above and `getValue`, `setValue`,
  `setLevel`, `setReadOnly`, `insertImage`, `completePick`, `flush`, `focus`, `dispose`. Events: `ready`, `change`,
  `pickimage`, `pickkeyword`.
- **Behaviour** `data-mud="richtext"`: wraps a `<textarea>` (the HTML is written back to it, for plain forms) or the
  element's own HTML.
- **API** `getPlugin('richtext')`: `create`, `sanitize(html, { images })`, `levels`, the address checks.
- **Images** are off by default. `images: true` adds `<img src alt>` (http(s) or a site path only), asked in a small
  form, or through `pickimage` with `imagePicker: true`. Content's server sanitizer drops images, so turn this on only
  for values stored by something that keeps them.
- **Keyword links** are off by default. `keywordPicker: true` adds a button (Ctrl+Shift+K, `full` level) that raises
  `pickkeyword` with `{ requestId, text }` (the selected words); the host shows its keyword search and answers with
  `completePick(requestId, { url, text })`, or `null` when the user gave up. The editor knows nothing about keywords.
- A page that uses the built-in `create('richText', …)` needs no plugin; using both downloads ProseMirror twice.

### JSON Diagram Viewer (plugin)

Shows JSON as an interactive tree and as a diagram of cards joined by Bezier edges (zoom, pan, pinch, minimap): collapse
and expand, search with Arabic folding, the path of the selected node (`$.items[3].name`), copy a path or a subtree. Arabic and right-to-left ready
(`src/json-diagram/`, demo: `demo/json-diagram.html`). Styles are inside the plugin file; it imports nothing from MudTail.

```js
import { use, createComponent } from 'mudtail';
import jsonDiagram from 'mudtail/json-diagram';   // or loadPlugin('./mudtail.json-diagram.js')

use(jsonDiagram);
const viewer = createComponent('json-diagram', host, { text: '{"a": [1, 2]}', expandDepth: 2 }, (name, payload) => {});
viewer.setData(valueOrText);  viewer.search('احمد');  viewer.select('$.a[1]');  await viewer.copyPath();
```

- **Options:** `data` (a value) or `text` (JSON text), `expandDepth` (2), `maxStringLength` (80), `showArrayLengths`,
  `direction` ('ltr' | 'rtl', default: the page's), `height`, `label`, and the parse limits `maxBytes` (5 MB),
  `maxDepth` (200), `maxNodes` (200 000); `view` ('tree' | 'graph'), `repair` (true: invalid text is retried with comments, trailing commas, 'single quotes', bare
  keys, True/None and a missing closing bracket fixed; event `repair`), `fileName` (for saved pictures), and for the diagram `maxRows` (members a card
  lists before "N more", 40) and `maxGraphNodes` (cards, 20 000).
- **Methods:** `exportSvg()` (the whole open diagram as stand-alone SVG text), `exportPng(scale)` (a Blob), `saveAs('svg' | 'png')` (downloads),
  `locate(path)` (`{ start, end, line, column, endLine, endColumn }` of a node in the source text, when the data came as
  text), `getText()`, `setView('tree' | 'graph')`, `getView`, `fit`, `zoom(factor)`, `setData`, `getStats`, `expandAll`, `collapseAll`, `expandToDepth(n)`, `expandTo(path)`, `select(path)`,
  `search(text)` (returns the count), `nextMatch`, `previousMatch`, `getPath`, `copyPath`, `copySubtree`, `getSubtree`,
  `focus`, `dispose`.
- **Events:** `ready { nodes, depth }`, `select { id, path, kind, value, count }`, `toggle`, `search { query, count }`,
  `view { view }`, `export { format, bytes, width, height, saved }`, `repair { fixes, text }`, `copy { what, ok, length }`, `error { reason, line, column }`, `limit { limit: 'bytes' | 'depth' | 'nodes' | 'graph' | 'export', max }`.
- Invalid or too large JSON is reported and the last good document stays. Text is always set with `textContent`;
  `__proto__` is an ordinary key; numbers keep their digits. The tree is a WAI-ARIA tree (arrow keys, Home/End,
  Enter, `*`; Left and Right swap in RTL) that only draws the rows on screen. The diagram is layered left to right
  (mirrored in RTL), draws only the cards in view, measures Arabic text with the real font, and shares the selection and
  the search with the tree; the tree is its text outline. Wheel zooms, drag pans, `0` fits, arrows pan, `+`/`-` zoom.
- **Blazor:** `MudTailJsonDiagram` (ModularBlazor.Abstractions) wraps it read-only: `Json` (text), `View` (`JsonDiagramView.Tree` or `Graph`), `ExpandDepth`, `Label`, `FileName`, `Height`, `Dir`; a new `Json` replaces the document. UI.MudTail ships the plugin and loads it with the first viewer. The host's API payloads page (`/api-payloads`) uses it.
- **Without the viewer:** `parseJson`, `buildModel`, `pathOf`, `resolvePath`, `searchModel` live in
  `src/json-diagram/model.js`, and `layoutGraph` in `layout.js`, `locate` and `repairJson` in `source.js`, `buildSvg` in `export.js` (no DOM).
  The demo (`demo/json-diagram.html`) is the split view: a MudMonaco editor beside the viewer (editing feeds the diagram after
  250 ms and a mistake keeps the last good one; selecting a node selects its text), with Format and Repair buttons. The
  plugin itself does not import Monaco.

### Journal Entry Grid (plugin)

A data-entry block for accounting, in the style of an Oracle Forms tabular form (`src/journal-entry-grid/`): account
code, account name, description, debit and credit, with a current-record marker, a list of accounts, checks on every
row, totals, and a balance before posting. It is opt-in, like every plugin:

```js
import { use, createComponent } from 'mudtail';
import journal from 'mudtail/journal-entry-grid';   // or loadPlugin('./mudtail.journal-entry-grid.js')

use(journal);
const grid = createComponent('journal-entry-grid', host, { accounts: [{ code: '1010', name: 'Cash' }], rows, pageSize: 8 }, {
  save: async ({ rows, totals }) => { await saveDraft(rows); grid.markSaved(); },
  post: async ({ rows, totals }) => { await postEntry(rows); grid.markPosted(); },   // read-only from here
});
```

- **Keys:** Tab / Shift+Tab (fields), Enter / ↓ / ↑ (rows; Enter on the last row adds one), Page Up / Page Down or
  Ctrl+↑ / Ctrl+↓ (one block), Insert (new row), Ctrl+Delete (delete the row), F9 or Alt+↓ (list of accounts), Ctrl+S.
- **Checks:** a row has a debit or a credit, not both; an amount needs an account, and the account must be in the list.
  Amounts are added in minor units, so sums are exact. A misplaced separator (`1,5`) is an error, never another amount.
- **Save or post:** `save` takes an entry that does not balance yet, `post` does not. A refused entry raises `invalid`.
  Check the entry again on the server.
- **States:** `locked: true` on a row, `readOnly` on the entry. Both stay reachable with the keyboard.
- **Blazor:** `MudTailJournalGrid` (ModularBlazor.Abstractions) wraps it with `decimal` amounts; UI.MudTail ships the
  plugin and loads it with the first grid.
- **Without the grid:** `getPlugin('journal-entry-grid').validate(rows, { accounts })`, or `validateEntry` and `totals`
  from the package entry (no DOM needed).
- **Lite:** `use(journalEntryGrid)` from `mudtail/lite/journal-entry-grid`, with `mudtail/lite/plugins/journal-entry-grid.css`.

#### Document lines grid (same plugin)

The same plugin also has `document-lines-grid` for the lines of an invoice, bill, order or stock move: the journal
grid's block, keys, checks and locked or read-only states, with the columns the page defines (`text`, `code` with a list
and F9, `number`, `amount`, `percent`, and a calculated `total`). A column with a `role` (`quantity`, `price`,
`discount`, `tax`) takes part in the calculation: net = quantity × price × (1 − discount ÷ 100), tax = net × the tax
code's `rate` ÷ 100, each rounded half away from zero to the currency per line, in whole numbers (BigInt), so the lines
add up to the document exactly. Choosing a code can fill empty columns (`fill: { price: 'price', tax: 'tax' }`). Values
go in and out as text with a decimal point. Blazor: `MudTailLinesGrid` with `DocumentColumn`, `DocumentLine` and
`DocumentListItem`. Without the grid: `getPlugin('journal-entry-grid').validateLines(rows, { columns, lists })` and
`totalLines`. The demo has a "Document lines" example. Both grids share `model.js` (numbers, search, keys) and `lov.js`
(the list dialog); the lines grid is a second DOM engine, not a subclass of the journal grid.
  UI.MudTail does not copy this file into its `wwwroot` (as with the video plugin): a host that loads it at runtime
  serves it itself.

The demo's Components ▸ Plugins ▸ Rich text editor page shows it live, with an Arabic example and the HTML it writes.

### Calendars (plugins)

Two opt-in plugins, built and shipped like the Journal Entry Grid: `calendar` (`src/calendar/`, a month view to pick a
date or a date range) and `task-calendar` (`src/task-calendar/`, month and week views of tasks and shifts).

```js
import { use, createComponent } from 'mudtail';
import calendar from 'mudtail/calendar';   // or loadPlugin('./mudtail.calendar.js')

use(calendar);
createComponent('calendar', host, { mode: 'range' }, { change: (e) => console.log(e.start, e.end) });
```

In Blazor use `MudTailCalendar` and `MudTailTaskCalendar` (ModularBlazor.Abstractions); UI.MudTail ships both plugins
and loads each with its first component. The options, events and methods are in the docs guides "Calendar" and
"Task calendar".

### Windows (core)

`openWindow(options)` opens a non-modal window: drag, resize, minimise to the taskbar, maximise, a stacking order,
the keyboard (arrows / Shift+arrows on the title bar, Alt+F6), screen reader roles, RTL mirroring. `MudDialog` stays
the modal dialog. `getWindowManager().attach(frame, options)` adopts a frame the caller rendered, which is how Blazor's
`ModuleDialogHost` shows module dialogs as windows (`attachWindow` in the Blazor build); `trapFocus(el)` keeps Tab in a
modal dialog. See the demo's Windows page.

### Style tokens (pack `editorial`)

The CSS behind DynamicFields' style properties and the designer's per-view placement. A renderer writes attributes,
never classes:
- `data-mb-<token>` for the base (Mobile);
- `data-mb-<token>-<sm|md|lg|xl>` where a view changes it (Tablet is `md`, Desktop `lg`).

| Token | Values |
| --- | --- |
| `width` | `content` · `wide` · `full` · `half` · `third` |
| `align` | `start` · `center` · `end` |
| `spacing` | `none` · `sm` · `md` · `lg` · `xl` |
| `tone` | `default` · `muted` · `accent` · `inverse` (palette colours) |
| `size` | `sm` · `md` · `lg` · `xl` |
| `level` | `h1` … `h6` |
| `aspect` | `auto` · `1-1` · `4-3` · `3-2` · `16-9` · `21-9` · `3-4` · `9-16` |
| `columns` | `1` · `2` · `3` · `4` · `5` · `6` · `12` |
| `layout` | `standard` · `wide` · `full` |
| `span` | `1` … `12` · `full` |
| `order` | `-1` … `24` · `first` · `last` |
| `hidden` | `true` · `false` (holds until a wider breakpoint sets it again) |

```html
<article data-mb-page data-mb-layout="standard">
  <section data-mb-columns="1" data-mb-columns-md="2" data-mb-columns-lg="3">
    <figure data-mb-aspect="16-9" data-mb-span-lg="2">…</figure>
    <aside data-mb-hidden="true" data-mb-hidden-md="false" data-mb-tone="muted">…</aside>
  </section>
</article>
```

- **Container queries.** Breakpoints are container queries on the element with `data-mb-page` (640 / 768 / 1024 /
  1280 px). The same CSS therefore lays out the canvas' device frame (itself a `data-mb-page`) and the live site,
  whatever the window's width.
- **Media.** Inside `data-mb-page`, images, video, audio and iframes are never wider than their block, and an image or
  video keeps its ratio, `data-mb-width="full"` included. The rules have no specificity, so the `aspect` boxes and your own CSS can size media.
- **RTL and colours.** Every rule is a logical property, so pages mirror in RTL. The scales are `--mb-*` variables on
  the page element, and the colours come from the MudTail palette.
- **Hidden blocks in the designer.** In the canvas (`data-mb-reveal-hidden` on the frame), hidden blocks stay visible,
  faded, so they can still be selected.

## Plugins

You can extend MudTail with your own components, `data-mud` behaviours, icons, texts, styles and design tokens, written in plain JavaScript with GSAP and Tailwind. A plugin is one object:
- `use(plugin)` installs it.
- `removePlugin(name)` undoes everything it registered and disposes its live components.

A plugin's components work in plain JavaScript (`createComponent`) and in Blazor (`create`, with `OnMudEvent`), just like the built-in ones. The demo's Plugins page runs a complete example, a kick-off countdown (`demo/plugins/countdown.plugin.js`).

```js
// countdown.plugin.js imports nothing, so a bundler and a runtime loadPlugin(url) can both use it
export default {
  name: 'countdown',
  version: '1.0.0',
  requires: { mudtail: '^0.1.0' },                        // also: plugins: { other: '^2.0.0' } or ['other']
  tokens: {                                               // --mud-countdown-* for the light and dark themes
    'countdown-digit-bg': { light: '#1f2937', dark: '#e5e7eb' },
    'countdown-accent': 'var(--mud-palette-primary)',
    'countdown-gap': { value: '.375rem', tailwind: 'spacing' },
  },
  styles: '.mud-countdown__cell { background: var(--mud-countdown-digit-bg); }',   // goes in @layer components
  icons: { stopwatch: '<circle cx="12" cy="14" r="8"/><path d="M12 10v4l2 2"/>' },
  messages: { ar: { 'countdown.kickoff': 'ضربة البداية' } },
  setup(ctx, options) {
    const { mudtail, gsap } = ctx;                        // the whole API and GSAP
    ctx.component('countdown', (host, opts, emit) => ({ setTarget() {}, dispose() {} }));
    ctx.behavior('countdown', (el) => ({ dispose() {} })); // data-mud="countdown"
    ctx.on('locale', () => {});                            // removed with the plugin
    return { pauseAll() {}, resumeAll() {} };              // the plugin's API: getPlugin('countdown')
  },
};
```

```js
import { use, createComponent, getPlugin, removePlugin } from 'mudtail';
use(countdown, { animate: true });
const match = createComponent('countdown', host, { to: kickOff }, { done: () => showToast('Kick-off!') });
getPlugin('countdown').pauseAll();
removePlugin('countdown');
```

- **Context:** `setup(ctx, options)` gets these:
  - Registration: `component`, `behavior`, `icons`, `messages`, `styles`, `tokens`.
  - Events: `on('theme' | 'locale' | 'direction' | anyWindowEvent, fn)` and `emit(event, detail)`, which raises `mud-plugin:<name>:<event>`.
  - Shared services: `mudtail` (the whole API), `gsap`, `t`, and `plugin(name)` (another plugin's API).
  - Clean-up: `signal`, an `AbortSignal` aborted when the plugin is removed, and `track(cleanup)`.
  - For .NET: `emitter(dotNetRef)` and `handle(obj)`, whose handles the Blazor module's `dispose()` and `activeCount()` also cover.
- **No `import 'mudtail'` in runtime plugins:** a plugin loaded from a URL can't resolve `'mudtail'`, because the browser has no bundler. Build plugins against `ctx.mudtail` and `ctx.gsap`, and the same file works in both setups.
- **Async setup:** `setup` may return a promise. `use()` then returns at once, and `record.ready` resolves once setup finishes. `loadPlugin(url | module, options)` waits for that. If setup fails, everything the plugin had registered is rolled back.
- **Safety rails:**
  - `definePlugin` checks a definition when it is written, so unknown keys and bad names fail early.
  - Built-in component names are reserved.
  - A plugin that replaces a behaviour or icon puts the original back when removed.
  - A plugin that others require can't be removed first unless you pass `{ force: true }`.
- **Behaviours and existing markup:** a behaviour registered later also starts on elements already on the page. When it is removed, its live instances are disposed.
- **Events:** `mud-plugin-installed` and `mud-plugin-removed` fire on `window`, with `{ name, version }` as the detail.

### Plugins and Tailwind

Plugin styles go inside `@layer components`, so Tailwind utilities still override them. You can change the layer with `setPluginStyleLayer`.

Tailwind runs when the app is built, so an app adds each plugin's theme to its stylesheet once:

```bash
npx mudtail-plugin-css ./plugins/countdown.plugin.js --source ./plugins --out ./styles/plugins.css
```

```css
@import "tailwindcss";
@import "mudtail/tailwind.css";
@import "./plugins.css";      /* @theme inline { --color-countdown-digit-bg: var(--mud-countdown-digit-bg); … } */
```

- **Colours:** colour tokens become Tailwind colours, such as `bg-countdown-digit-bg` and `text-countdown-accent`. They follow dark mode and runtime changes.
- **Other namespaces:** give a token `tailwind: 'spacing' | 'radius' | 'shadow' | 'font' | 'text' | 'ease' | 'animate' | 'blur'`, or `false` to leave it out of Tailwind.
- **`--source`:** adds an `@source` line, so Tailwind also scans the plugin's own files for the classes they use.
- **In code:** `pluginTailwindCss(plugin, { source })` returns the same CSS.

### Plugins from Blazor

Ship the plugin file in a Razor class library's `wwwroot` and load it at runtime. The URL is resolved against the page.

```csharp
var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
await mud.InvokeAsync<JsonElement>("loadPlugin", "./_content/MyCompany.Plugins/countdown.plugin.js", new { animate = true });

_countdown = await mud.InvokeAsync<IJSObjectReference>("create", "countdown", host,
    new { to = Match.KickOff, label = Match.Title }, DotNetObjectReference.Create(this));   // OnMudEvent("tick" | "done", …)

var api = await mud.InvokeAsync<IJSObjectReference>("plugin", "countdown");            // the plugin's API
await api.InvokeVoidAsync("pauseAll");
var left = await mud.InvokeAsync<string>("invokePlugin", "countdown", "format", Match.KickOff);
```

The Blazor plugin functions are listed in the Lifecycle table under "Using it from Blazor".

### Ads (Google Ad Manager)

The `ads` plugin (`src/ads/`) serves Google Ad Manager display ads (AdSense as backfill) in
`<div class="mud-ad" data-mud="ad-slot" data-ad-id="top"></div>` elements. Each slot keeps its room before the ad
arrives (no layout shift), is labelled «إعلان» / "Advertisement", loads lazily near the viewport (GPT's
`enableLazyLoad`), waits for the visitor's TCF v2 consent (Google = vendor 755; non-personalised or Limited Ads when
that is all consent allows; the page is never blocked), and collapses when no ad comes. The `mobile-anchor` slot is
fixed to the bottom on phones only, never taller than 30 % of the screen, with a close button. Removing an element
(a Blazor route change) destroys its GPT slot.

The page config is the Ads Server's JSON (`GET /api/ads/public/page?post=…&section=…&lang=…`, module
`ModularBlazor.Modules.Ads.Server`): `enabled`, `gpt.networkCode`, `gpt.lazy`, `cmp`, `label`, page `targeting`
and `slots` (`id`, `type`: `top-banner` | `in-article` | `mobile-anchor` | `sidebar`, `adUnit`, `sizes` per
`minWidth`, `reserve` heights for `mobile`/`desktop`, `closable`). `parseAdsConfig` (exported from `mudtail/ads`)
checks it: a bad slot is dropped with a reason, the others still serve.

Two editions, one behaviour:

| Edition | File | For |
| --- | --- | --- |
| Plugin | `dist/mudtail.ads.js` (`import ads from 'mudtail/ads'`) | MudTail pages and Blazor: `use(ads, { config })` or `loadPlugin(…)`; `getPlugin('ads').configure(config)` after a route change |
| Site | `dist/mudtail.ads.site.js` | Server-rendered public pages (Module.Site): no MudTail runtime, about 6 kB gzipped |

```html
<div class="mud-ad" data-mud="ad-slot" data-ad-id="top"></div>
<script type="application/json" id="mud-ads-config">{ "enabled": true, "gpt": { "networkCode": "1234567" }, "slots": [ … ] }</script>
<script type="module" src="/_content/soft.square.net.UI.MudTail/js/plugins/mudtail.ads.site.js"></script>
```

The site edition reads `#mud-ads-config`, fills every `[data-mud~="ad-slot"]`, and offers `window.mudAds`
(`attach`, `detach`, `configure`, `config`, `slots`). Its styles go in through a constructed stylesheet, so a strict
`style-src` needs no `'unsafe-inline'` for them (GPT and the CMP still need their own CSP sources). Slots raise
`ad:requested`, `ad:rendered` (`detail.size`), `ad:empty` (`detail.reason`: `no-fill` | `unavailable`) and
`ad:closed`, and carry `data-state` (`loading`, `requested`, `rendered`, `empty`, `failed`, `off`, `closed`).
The demo page (Components ▸ Plugins ▸ Ads) uses Google's public GPT test network (`/6355419/…`), in LTR and RTL.

#### Header bidding (Prebid, G2)

An optional `prebid` block in the page config turns on Prebid.js with the self-hosted Prebid Server:
`{ enabled, timeoutMs, pbsTimeoutMs, failsafeMs, pbsUrl, accountId, currency: "USD", priceGranularity: { buckets: [{ max, increment }] },
floors: { url }, bidders: [{ code, mode: "server" | "browser", params: { <slotType>: { … } } }], analytics: { url, sample } }`.
Absent or `enabled: false` leaves the plugin exactly as above and loads no Prebid code. When on:

- The custom Prebid build `dist/mudtail.prebid.js` (a classic script; UI.MudTail serves it next to the ads script) loads
  lazily after GPT is up. `npm run build:prebid` builds it from the Prebid.js release pinned in
  `src/ads/prebid/build.config.mjs` (modules: consentManagementTcf, tcfControl, priceFloors, currency, gptPreAuction,
  prebidServerBidAdapter, userId, sharedIdSystem, id5IdSystem, uid2IdSystem, houseBidAdapter (ours, see G3c), plus the browser bidders listed there or in `PREBID_BIDDERS`); `build:ads` runs it. The first
  run installs Prebid.js into `node_modules/.cache/mudtail-prebid` (a few minutes, Node 24+).
- GPT's initial load and its own lazy loading are off. When a slot comes within the lazy margin of the viewport (the same
  `fetchMarginPercent`, times `mobileScaling` on phones) the auction runs, Prebid sets `hb_pb`, `hb_bidder`, `hb_pb_<bidder>`
  … on the GPT slot (`setTargetingForGPTAsync`), and the slot is refreshed. Prebid late, failing, blocked, or without a
  unit for the slot: after `failsafeMs` the slot is requested without bids. The page is never blocked; SafeFrame stays forced.
  The slot raises `ad:auction` (`detail.status`: `bids` | `failsafe` | `error` | `skipped`, `detail.ms`) before `ad:requested`.
- Consent: Limited Ads (no storage consent) skip the auction; otherwise Prebid's TCF modules enforce purposes and vendors
  per bidder.
- Analytics: `analytics.sample` is a whole percent (1-100). A sampled page view turns Prebid's events into one event
  per bid or outcome (`bid`, `won`, `belowfloor`, `timeout`, `nobid`; a winner is reported as `bid` and `won`) and posts
  them with `sendBeacon`, at most 40 per post: `{ "sample": 10, "events": [{ "bidder", "slotType", "size": "300x250",
  "outcome", "cpm": <USD or null> }] }` (`application/json`). The server buckets the CPM and adds the viewer's tier itself.
  Since G2.5 an event may also carry `reason` (`floor` for `belowfloor`, `timeout` for `timeout`, `lost-google`, `lost-other`)
  and `dealId` (the bid's own deal id, only when it has one), and there is a sixth outcome, `lost`: a bid cleared the floor
  but its creative never reported `bidWon`, because GPT rendered something else. The verdict waits 3 s after GPT's
  `slotRenderEnded` (the creative sends `bidWon` after the render), then reports the slot's highest bid as `lost` with
  `lost-google` when `isBackfill` was true (AdSense) and `lost-other` for another line item. An empty render is no verdict.
  No creative, advertiser or line item ids are sent.
- Contextual signals: an optional `prebid.ortb2` (from the Ads Server) goes to `pbjs.setConfig({ ortb2 })`, so browser
  bidders and Prebid Server see it: `{ "site": { "keywords": "a,b", "cat": ["IAB1-2"], "sectioncat": [], "pagecat": [],
  "cattax": 7, "content": { "language": "ar", "keywords": "a,b", "cat": [], "cattax": 7 } } }`. Only strings and lists of
  strings (`cattax`: a small integer) are kept; strings are cut at 200 characters, lists at 10 items, anything else is dropped.
- User IDs (G2.5 H3): an optional `prebid.userIds` lists only the providers the admin enabled: `[{ "name": "sharedid" | "id5" | "uid2",
  "params": { … } }]` (`id5`: `partner`, a number; `uid2`: `serverPublicKey`, `subscriptionId`; params are public strings of
  `A-Z a-z 0-9 + / = _ . : -`, at most 200). All three need a **personalised** TCF decision (purposes 1, 3 and 4), or no GDPR/CMP: with
  `npa` none is configured, and what Prebid kept for them is deleted. They become `userSync.userIds` (cookie or localStorage, at most 30 days, `enforceStorageType` on); Prebid only starts the modules
  that are configured, so no other source reaches a bidder (Prebid 11 has no `eidsAllowList`). Prebid's `tcfControl` blocks each module
  until the visitor consented to storage (purpose 1) and to the provider's vendor; with a CMP that says GDPR does not apply
  they run. SharedID is first-party; ID5 and UID2 involve third parties, so the privacy policy must name them. No id is
  ever derived from an account, and a raw email is never sent. The `uid2` entry is read like `prebid.uid2` below and only runs with the reader's sign-up.
- **UID2 from the reader's own sign-up** (optional `prebid.uid2`: `{ "serverPublicKey": "UID2-X-…", "subscriptionId": "…", "baseUrl"? }`, the
  UID2 operator's client-side values; the key is public). The newsletter sign-up pages (Module.Site, Module.Audience) keep one record in
  `localStorage` (`mudtail.audience.v1`: `{ state: "pending"|"active", hash, wording, at }`; `hash` = base64 SHA-256 of the normalised
  email, made in the browser, see `core/audience.js`). The plugin only **reads** it. Prebid's `uid2IdSystem` gets the hash
  (`userSync.userIds`, token kept under `mudtail_uid2`) **only when** the record is `active` (mail link confirmed *and* the separate ad-ID
  box ticked), the page config has `prebid.uid2`, and the TCF decision is *personalised* (or there is no GDPR/CMP). Otherwise no ID is
  configured and a token kept from an earlier visit is deleted (the sign-up record stays, as consent may come back). No auction ever
  waits for the ID; the email never leaves the browser, no server of ours receives the hash; bidders see the UID2 token, not the email.
  The opt-out pages delete the record and the stored token (`forgetUid2`). The Prebid build now includes `userId` and `uid2IdSystem`
  (rebuilt with `npm run build:prebid`; 307 kB since the `house` bidder). Not covered by tests: the real UID2 operator and a real Prebid auction.

#### House ads (G3b)

An optional `house` block in the page config lets the Ads Server fill a slot with a booked sponsorship or one of our own
campaigns, with no GPT, no Prebid and no consent wait: `"house": { "url": "/_ads/house", "eventsUrl": "/_ads/house-events" }`
(each a `/path` on the site or an `https://` address; both are needed, otherwise the block is ignored with a note in
`errors` and nothing changes). Without it the plugin behaves exactly as above.

- **One decision call per page view.** The first slot to attach starts a `POST house.url` with `{ section, lang, post, auction,
  device: "mobile" | "desktop", slots: [{ code, type, width?, height? }] }` (at most 20 slots; `width`/`height` are the largest fixed
  size the slot may serve at the current screen width). Slots that attach in the same tick join that call; a slot attaching later
  makes its own call. The reply `{ slots: { <code>: { outcome: "sponsor" | "house" | "bid", creative? } } }` is checked: a creative is
  `{ id, kind: "image" | "native", width, height, alt, title, sponsor, image, click }`.
- **`sponsor` and `house`** slots are drawn by `ads/house.js`: the picture (an `<img>` with `alt` and the reserved size), or a native
  card (picture, title, «برعاية» / "Sponsored by" and the sponsor's name). All text is set with `textContent` and attributes, never HTML.
  A picture is used only when its address starts with `/` (a path on the site, not `//host`) or `https://`; the link only when it is
  `https://`, and opens in a new tab with `rel="sponsored noopener"`. A creative that breaks these rules counts as `bid`. The label,
  the reserved room, `data-state` (`loading` then `rendered`, or `failed` when the picture will not load), the mobile anchor's close
  button, RTL mirroring and `dispose()` work as for GPT slots; `ad:rendered` carries `detail.house = true`, `detail.creativeId` and
  `detail.outcome`. House slots are never refreshed.
- **`bid`, an error, a non-2xx reply, no answer within 400 ms, or no `house` block** continue as before (consent, GPT, Prebid). After one
  failed call the rest of that page view skips the call, so a broken endpoint costs one wait, not one per slot. A slot waits for the house
  answer before GPT is loaded, so a page whose slots all go to bidding pays at most that round trip.
- **Consent.** House ads never wait for the consent dialog, and the call carries no viewer id (no cookies, `credentials: "omit"`).
  `auction` tells the server whether consent already allows an auction, read without waiting (`peekAuction`): no CMP on the page and none
  in the config → `true` (the same answer the GPT path gets); a CMP that answers `getTCData` at once with a final decision → that
  decision (`false` for Limited Ads); anything else (CMP still loading, dialog open, no answer yet, an error) → `false`. `false` never
  claims a consent the visitor has not given; the server then lets a matching house campaign fill the slot.
- **Counting.** `POST house.eventsUrl` with `{ events: [{ type: "shown" | "click", creative, slot }] }` through `navigator.sendBeacon`
  (fetch with `keepalive` when the beacon is missing or refuses). `shown` is sent once per slot per page view when at least half of the
  slot has been in view (`IntersectionObserver`, threshold 0.5; without it, when the ad renders) and only after the picture has loaded;
  `click` on each click of the link (a middle click too). Nothing that identifies the viewer is sent. A new `configure()` starts a new page
  view (the batch and the `shown` counts start over), as for a Blazor route change.

#### House campaigns in the auction (G3c)

A `bid` slot of the house reply may carry `bid: { cpm, currency: "USD", creative }` (an eligible CPM campaign; the creative has the shape
of a sponsor creative, with a width and height). When that happens **and** the page config has a `house` block **and** Prebid is in use
(the page config has `prebid.enabled` and consent allows an auction, the same rule as before), the plugin adds the bidder `house`
(`params: {}`) to that slot's Prebid ad unit, so the campaign competes on price with the other bidders and, through GAM, with AdX.
A `bid` without a usable price (zero, not USD, over 1000), without a creative or whose size is not one of the slot's sizes at that
width is ignored; sponsor and house slots never reach Prebid. Prebid's price floors and currency conversion apply to it as to any bidder.

- **No network call.** `src/ads/prebid/house/houseBidAdapter.js` is a Prebid 11 module (`registerBidder`, code `house`, banner). Prebid has no
  runtime adapter registration, and `bidderFactory` always makes an HTTP request, so the module swaps the `ajax` its `callBids` receives for a local
  one that answers with the request's own data: the bid is read from `window.__mudtailHouseBids[adUnitCode]`, put there by the plugin just
  before `requestBids`. Validation, floors, currency, events and targeting stay Prebid's own. TCF vendor enforcement would drop a bidder with no
  Global Vendor List id, so the consent config lists `house` in `vendorExceptions` (it is first party and sends nothing).
- **Fixed markup.** The bid's `ad` is built by `buildHouseAd` (`house/houseBid.js`) from one template: every text and address is escaped,
  the picture must be a `/` path (made absolute on https pages, since the ad is drawn inside GAM's frame) or an https address, the click
  https only, the link opens in a new tab with `rel="sponsored noopener"`; native creatives become the same card. No script, no advertiser HTML.
  The bid has `netRevenue: true`, `ttl: 300` and `meta.advertiserDomains` from the click address.
- **Build.** `LOCAL_FILES` / `LOCAL_MODULES` in `src/ads/prebid/build.config.mjs` list our own Prebid files. `npm run build:prebid` copies
  them into the cached Prebid tree (`modules/houseBidAdapter.js`, `libraries/mudtailHouse/houseBid.js`) before the gulp build and adds
  `houseBidAdapter` to the module list. The pure part (`houseBid.js`) is tested in node; the adapter itself is not, only the built file was run
  in a real browser against Prebid 11.55.0 (a bid of 2.5 USD came back with targeting `hb_bidder=house`, `hb_pb=2.50`).
- **Counting.** `POST house.eventsUrl` also takes `won` and `lost` (same body shape: `{ type, creative, slot }`), once per slot per page view:
  `won` on Prebid's `bidWon` for bidder `house`; `lost` on `auctionEnd` when the house bid took part and is not the highest bid of its ad
  unit (or was dropped by a floor). When the house bid is the highest at `auctionEnd`, GAM still chooses between it and AdX, so nothing is sent
  then. **Documented limitation:** when GAM delivers a house bid, the ad is drawn by Prebid's universal creative inside GAM's frame, so `shown`
  and `click` happen there and the page does not count them. In G3c `shown` for GAM-delivered house bids is approximated by `won`; a house bid
  that loses in GAM after having been the Prebid winner is neither `won` nor `lost`. `shown` and `click` are still counted by the page for ads it
  draws itself (the G3b path).
- Not covered by tests: delivery through real GAM line items and Prebid's universal creative. The Ads Server's line items for
  `hb_bidder=house` are its own change.

#### Ad refresh (G3d)

Reloads an ad in the same slot so one page view can earn more than one impression. **Off by default**: it runs only when the page config has a
valid `refresh` block, which the Ads Server writes only when the admin switched it on.

```json
"refresh": { "seconds": 60, "max": 3 }
```

`seconds` must be 30 to 300 and `max` 1 to 5 (whole numbers). Anything else (or no block) means refresh is off; the plugin clamps nothing.
Only slots whose own config has `"refresh": true` refresh: the Ads Server sets it on refreshable slot types that no direct deal holds.

Rules fixed in code (`src/ads/refresh.js`), one controller per slot, started when the slot's first normal bid ad has rendered:

1. The waiting time counts only while at least half of the slot is in view, the tab is visible and the window is focused. It pauses otherwise and
   resumes with the time left (it does not restart). Without `IntersectionObserver` nothing refreshes.
2. The previous ad must have rendered (not empty) and been viewable (GPT `impressionViewable` after its last load).
3. At most `max` refreshes per slot per page view, and only for slots marked `refresh: true`.
4. Only normal `bid` outcomes: sponsor and house slots, direct-deal slots, closed or collapsed slots and empty slots never refresh.
5. Each refresh first reads the consent decision again: if an auction is no longer allowed (or the CMP does not answer in 1.5 s) the slot stops for
   good. Then the last round's `hb_*` key-values are cleared (`staleKeys`), a new Prebid auction runs for the ad unit **without the house bidder**
   (house counts stay one per slot per page view), and the slot is requested again. On a page without Prebid only the request is repeated, under
   the same rules. Any failure stops that slot.
6. `ad:refresh` (detail: `{ id, type, adUnit, count }`) fires on the element after each refresh; `dispose()` clears every timer and observer.

**Warning:** refresh must be declared to Google before it is switched on. Careless refresh (short intervals, ads not in view, refreshed AdSense
backfill) is an ad-policy risk for the AdX account. Real viewability and Google's response cannot be verified without a real account.
Tests: `src/ads/refresh.test.js` (controller, config) and `src/ads/runtime.refresh.test.js` (wiring), all with fake clocks.

## 3D, VR and AR (XR)

A plugin with two components: `xr-player` shows a scene (glTF/GLB, OBJ and STL models, pictures, 360° panoramas, text,
sanitised HTML panels, hotspots and links between scenes) with orbit, walk, fly and look controls, and VR/AR where the
browser has WebXR; `xr-designer` makes those scenes and exports a self-contained player page.

```js
import { use, createComponent } from 'mudtail';
import xr from 'mudtail/xr';              // or 'mudtail/xr/player' on public pages

use(xr);
createComponent('xr-player', host, { sceneSrc: '/scenes/hall.json' });
createComponent('xr-designer', other, {}, { save: ({ json }) => store(json) });
```

Markup works too: `<div data-mud="xr" data-scene-src="/scenes/hall.json"></div>` (needs `autoInit()`). The demo is
`/xr.html` and Components ▸ Plugins ▸ 3D & XR. The scene document, the Designer and the limits are described in
[docs/xr-scene-format.md](docs/xr-scene-format.md).

**Floor plans.** The Designer's "Floor plan" button draws a building: import a CAD drawing (DXF), or trace a picture or
a PDF page (two clicks set its scale); draw walls, put doors and windows on them, name the rooms, group them into apartments and stack floors. The
3D view beside it follows every change, and the player shows the building with a floor picker. The "Furniture" tool
places sofas, beds, kitchen and bathroom pieces from a built-in catalogue (drawn in code, no model files): a piece
dropped near a wall turns its back to it, and each one can be moved, turned, resized and recoloured. Arabic texts ship
with the plugin and the layout follows `dir`.

**CAD drawings.** "Open drawing" also takes an ASCII DXF file (save DWG as DXF). You say which layers are walls, doors and
windows (common English, Arabic, French, Spanish and German layer names are recognised), and each pair of facing wall
lines becomes one wall; a drawing with single lines gives one wall per line. The drawing stays underneath to check the
result against. `demo/xr/flat.dxf` is a small one to try.

**A room from a 360° photo.** "Room from 360° photo" shows an equirectangular (2:1) photo from a 360 camera or a phone's
photo-sphere mode. Click the corners where the walls meet the floor, going round the room, and a ceiling corner if you
want its height; press Door or Window and click two opposite corners of each one; then put the room on the plan, where it lines up with the walls already there. Sizes come from the
camera's height above the floor, so enter it as measured, and keep the camera level. They are estimates, not a survey.
The photo is only used for tracing and is not stored. `demo/xr/room360.svg` is a drawn one to try (camera 1.5 m).

**The photo on the walls.** "Keep the photo on the walls" cuts each wall out of the 360° photo and hangs it on that
wall in 3D, open at the doors and windows you marked. It is off by default, because it stores those parts of the photo in
the scene (and in exported players). Furniture standing against a wall shows flat in the picture.

**Walls from a PDF.** After opening a PDF drawn by CAD software, "Find walls in this PDF" reads its lines and previews
walls as for DXF. The sheet's own layers are used when the file kept them; otherwise lines are grouped by width and
colour and the heaviest are taken as walls. The scale written on the sheet ("1:100") is picked up, else 1:100. Check
both before importing. Scanned pages have no lines: trace those.

**RoomPlan scans.** "Open drawing" also takes a RoomPlan `CapturedRoom` saved as JSON: walls, doors, windows and the
furniture the catalogue has a match for, on a new floor unless the current one is empty. Apple does not document the
file's layout and this has not been tried on a real export. RoomPlan measures wall faces, so the thickness is the
editor's.

**Furniture in your room.** On a phone with WebXR AR, "See it in my room" puts the chosen piece on the real floor at its
size: tap to place or move it, Turn rotates it.

**Measure a room with a phone.** On an Android phone with AR (Chrome, ARCore), the floor plan also offers "Measure with
AR". Point at each floor corner and tap, then aim at a top corner and tap for the ceiling; the room is put on the plan
like the one from a photo. Sizes are approximate. It is not offered on iOS, which has no WebXR. The page must be served
over HTTPS, or from localhost: to try a dev server from a phone over USB, use Chrome's port forwarding
(`chrome://inspect` on the computer).

## Using it from Blazor

The Default layout module bundles MudTail's Blazor interop (`mudtail/blazor`) into its `js/module.js` and `css/main.min.css`. Once that layout is active, every module can use this one shared runtime instead of shipping its own:

```csharp
// The interop object the layout's module.js returned to moduleHost
var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
await mud.InvokeVoidAsync("toast", "Saved", "success");
```

To ship MudTail in another app instead, copy `dist/mudtail.blazor.js` and `dist/mudtail.css` into its `wwwroot` and import it:

```csharp
await using var mud = await JS.InvokeAsync<IJSObjectReference>(
    "import", "./_content/<Assembly>/js/mudtail.blazor.js");

await mud.InvokeVoidAsync("init", new { primary = "#594ae2", isDark = false });   // once per app
await mud.InvokeVoidAsync("toast", "Saved", "success");

// Render a component into an element Blazor renders empty: <div @ref="host"></div>
_tabs = await mud.InvokeAsync<IJSObjectReference>("create", "tabs", host,
    new { tabs = new[] { new { id = "news", label = "News", content = "" } } },
    DotNetObjectReference.Create(this));

await _tabs.InvokeVoidAsync("setActive", "news");
await _tabs.InvokeVoidAsync("dispose");   // in DisposeAsync
```

Component events come back to .NET as one callback:

```csharp
[JSInvokable] public Task OnMudEvent(string name, JsonElement payload) { ... }
```

### Code loaded on first use

`mudtail.blazor.js` leaves its largest components out of the entry: **dock**, **tree**, **image-editor**,
**explorer** (which uses the tree), **designer** (the canvas, with the `designer` and `editorial` packs) and **monaco**
sit in `chunks/` next to it, with their stylesheets in `packs/`. `create('dock', …)`, `create('canvas', …)`,
`create('monaco', …)` and the rest return a promise of the handle the first time, while the chunk loads; Blazor's
`InvokeAsync` awaits it either way. Everything else, including the data table, is in the entry.

| Call | What it does |
| --- | --- |
| `load(area)` | Imports one of `dock`, `tree`, `image-editor`, `explorer`, `designer`, `monaco` and its packs; resolves to its exports (`MudDock`, `MudTreeView`, `MudCanvas`, `MudMonaco`, …). `areaNames()` lists them. |
| `setPackBase(url)` | Where the packs are: `<url><name>.min.css`. Call it before `init`; `null` (the default) loads no pack, for when the app ships the full `mudtail.css`. |
| `setMonacoBase(url)` | Where Monaco's workers are: `<url>editor.worker.js`, `json.worker.js`, …. Call it before the first editor. |
| `loadPack(name)` | Adds one pack's `<link data-mud-pack>` once; resolves when it has loaded. `removePacks()` takes them all out. |

Plugins get `load` and `loadPack` on the host object too. An app that bundles `dist/mudtail.js` gets everything in its
own bundle; `src/index.js` still exports the four components.

### Lifecycle

Every function that sets something up returns a **handle with `dispose()`**. Call it from your component's `DisposeAsync`. Calling it twice is harmless.

| Call | Returns | Notes |
| --- | --- | --- |
| `init(options)` | the theme | Once per app. Options: `primary`, `secondary`, `borderRadius`, `isDark`, `numerals` (`'auto'`, `'latn'`, `'arab'` or `'arabext'`), `locale` (+ `persistLocale`), `dir`, `lang`, `autoInit`. Any other key is ignored, so it is safe as a module entry point. |
| `create(name, host, options, dotNetRef)` | handle | One of the components in the table below; `componentNames()` lists them. |
| `behavior(name, element)` | handle or `null` | One behaviour on one element Blazor rendered: `ticker`, `score-strip`, `lightbox`, `mega-nav`, `reading-progress`, `theme-toggle`, `password-toggle`, `stat-bars`. Attach in `OnAfterRenderAsync(firstRender)`. Returns `null` when the markup doesn't fit. |
| `autoInit(root)` | handle (`refresh`, `dispose`) | All `data-mud` behaviours under `root`, kept in sync with what Blazor renders. The Default layout already runs one on `<body>`. |
| `ripple(element)`, `tooltip(element, text, position)` | handle | For Blazor-rendered buttons and other elements. |
| `lightbox(items, index)` | handle (`next`, `prev`, `show`, `close`, `dispose`) | Opens a viewer on `[{ src, caption, alt }]`. |
| `observeTheme(dotNetRef)`, `observeDirection(dotNetRef)`, `observeLocale(dotNetRef)` | handle | Raises `OnMudEvent("theme", theme)`, `OnMudEvent("direction", "ltr" \| "rtl")` or `OnMudEvent("locale", { locale, dir })`. |
| `setTheme`, `toggleDark`, `getTheme`, `setDirection`, `toast` | value | No setup, so nothing to dispose. |
| `buttonLoading(element, bool)`, `pageLoading(true | false | percent)` | nothing | A busy state on a Blazor-rendered button; the page-top loader (calls nest). |
| `dispose()` | count | Disposes every handle still alive. The Default layout calls it when moduleHost deactivates it. |
| `activeCount()` | number | Handles still alive: a quick leak check. |
| `loadPlugin(url, options)`, `loadPlugins([{ url, options }])` | plugin description | Loads and installs plugins at runtime (URL resolved against the page). Their components then work with `create`. |
| `plugin(name)` | the plugin's API | Use it as an `IJSObjectReference`. `invokePlugin(name, method, …args)` calls one method. |
| `plugins()`, `removePlugin(name, force)` | list, bool | Lists the installed plugins, or removes one with everything it registered. |
| `observePlugins(dotNetRef)` | handle | Raises `OnMudEvent("plugin", { action: "installed" \| "removed", name, version })`. |

| `create` name | Events | Handle methods |
| --- | --- | --- |
| `button` | `click` | `dispose` |
| `autocomplete` | `select` (value) | `setValue`, `dispose` |
| `tabs` | `change` (tab id) | `setActive`, `setPosition`, `dispose` |
| `accordion` | none | `dispose` |
| `drawer` | `open`, `close` | `open`, `close`, `toggle`, `setContent`, `setTitle`, `setAnchor`, `dispose` |
| `dialog` | `action` (action id), `close` | `open`, `close`, `dispose` |
| `datatable` | `query` ({ requestId, query, filter }), `rowclick`, `selection`, `create` / `update` / `delete` ({ requestId, … }), `action`, `changed` | `setData`, `setPage`, `failPage`, `reload`, `setQuery`, `getQuery`, `getSelection`, `clearSelection`, `openCreate`, `openEdit`, `deleteRow`, `completeEdit`, `failEdit`, `addRow`, `updateRow`, `removeRow`, `dispose` |
| `progress` | none | `setValue`, `setBuffer`, `setIndeterminate`, `update`, `dispose` |
| `progressCircular` | none | `setValue`, `setIndeterminate`, `update`, `dispose` |
| `spinner` | none | `dispose` |
| `loading` | none | Covers `host`, which can be any element: `show`, `hide`, `setText`, `isVisible`, `dispose` |
| `tree` | `move` ({ id, from, to, source }), `change` (nodes), `select` (node), `toggle` ({ id, expanded }) | `setData`, `getData`, `select`, `toggle`, `expandAll`, `collapseAll`, `moveUp`, `moveDown`, `move`, `addNode`, `removeNode`, `updateNode`, `dispose` |
| `statCard` | none | Builds the stat hero card from data (see "Stat hero card"): `update(options)`, `dispose` |
| `imageEditor` | `opened`, `change` (edit state), `exported` ({ files, recipe }), `uploaded`, `save` ({ files, recipe }, with `saveWith: "dotnet"`), `error` | `open`, `getState`, `setState`, `undo`, `redo`, `reset`, `setTool`, `rotate`, `flip`, `straighten`, `adjust`, `applyPreset`, `crop`, `resize`, `zoomFit`, `exportImage` and `getFile` (bytes, as an `IJSStreamReference`), `exportSizes`, `getRecipe`, `applyRecipe`, `renderRecipe` (regenerate without the UI), `upload`, `download`, `dispose` |
| `dock` | `layout` (JSON) | `addPanel`, `show`, `openDocument`, `close`, `activate`, `getPanelState`, `setPanelState`, `resetLayout`, `clearSaved`, `serialize`, `load`, `dispose` (see "MudDock from Blazor") |

```csharp
@implements IAsyncDisposable
<div class="mud-ticker" @ref="_ticker">…</div>

@code {
    private ElementReference _ticker;
    private IJSObjectReference? _mud, _behavior;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        _mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
        _behavior = await _mud.InvokeAsync<IJSObjectReference>("behavior", "ticker", _ticker);
    }

    public async ValueTask DisposeAsync()
    {
        if (_behavior is not null) { await _behavior.InvokeVoidAsync("dispose"); await _behavior.DisposeAsync(); }
        if (_mud is not null) await _mud.DisposeAsync();
    }
}
```

Component options are inserted as HTML (titles, labels, tab content), so never pass unescaped user content to them.
