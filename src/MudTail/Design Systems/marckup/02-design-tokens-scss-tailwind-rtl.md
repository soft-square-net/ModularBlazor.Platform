# MudTail: Design System (Tokens, Theme, SCSS, Tailwind, RTL, Grid)

> Standalone knowledge file covering MudTail's visual foundation: design tokens, runtime theme, SCSS partials, the Tailwind v4 preset, right-to-left support, the grid, typography, and how the Blazor layout adopts all of it.

## 1. Architectural decisions

- **One token set.** Every colour, radius and z-index comes from MudBlazor-style CSS variables on `:root`: `--mud-palette-primary`, `-secondary`, `-surface`, `-background`, `-text-primary`, `-text-secondary`, `-lines-default`, `-divider`, `-info|success|warning|error`, plus `--mud-default-borderradius` and `--mud-input-borderradius`.
  - `Layouts.Default` dropped its own `--md-sys-color-*` palette and uses MudTail's tokens.
- **Dark mode** is `data-theme="dark"` on `<html>`, not the OS media query. The Tailwind `dark:` variant is pointed at it.
- **The runtime theme** (`src/core/theme.js`) holds `{ primary, secondary, borderRadius, isDark, numerals }`.
  - It is saved in `localStorage` (`mud_vanilla_theme_config`) and applied as CSS variables (also `-rgb` triplets).
  - Every change raises the `mud-theme-changed` window event.
- **The theme stores no direction.** Direction follows the UI culture (`setDirection` / `setLocale`).
- **RTL is built on logical properties** (`inset-inline-start`, `border-inline-end`, `padding-inline`, …). Anything that slides or offsets is multiplied by `--mud-dir` (1 in LTR, −1 under `[dir="rtl"]`). This came from the old `main.scss` `--direction-factor` idea.
- **`start` / `end` follow the writing direction; `left` / `right` are always physical.** This applies to drawer anchors, tab positions and tooltip positions, and `toPhysicalSide()` resolves them.
- **Tailwind v4 preset** (`src/styles/tailwind.css`): `@theme inline` maps tokens to utilities, so utilities follow the live theme, including dark mode and runtime changes.
- **The Blazor host page follows the theme.** While the layout is loaded, `_shell.css` points the host's `app.css` variables (`--bg`, `--accent`, …) at MudTail tokens.
- **Layering rule:** the host's `app.css` is unlayered, and unlayered rules beat layered ones. So **MudTail's CSS and `_shell.css` are loaded unlayered**, while Tailwind utilities stay layered. Tailwind's **preflight is left out** in the layout, because it would strip other modules' headings, lists and buttons.

## 2. Working code and configuration

### Runtime theme

```js
import { initTheme, updateTheme, getTheme, generateCssExport, generateScssExport } from 'mudtail';

initTheme();                                          // applies the saved theme
updateTheme({ primary: '#594ae2', secondary: '#ff4081', borderRadius: 6, isDark: true, numerals: 'arab' });
window.addEventListener('mud-theme-changed', (e) => console.log(e.detail));
```

```js
// src/core/theme.js (essentials)
export const DEFAULT_THEME = { primary: '#594ae2', secondary: '#ff4081', borderRadius: 4, isDark: false, numerals: null };
export function applyTheme(theme) {
  const root = document.documentElement;
  root.style.setProperty('--mud-palette-primary', theme.primary);
  root.style.setProperty('--mud-palette-primary-rgb', hexToRgb(theme.primary));
  root.style.setProperty('--mud-palette-secondary', theme.secondary);
  root.style.setProperty('--mud-default-borderradius', `${theme.borderRadius}px`);
  root.style.setProperty('--mud-input-borderradius', `${theme.borderRadius}px`);
  theme.isDark ? root.setAttribute('data-theme', 'dark') : root.removeAttribute('data-theme');
  if (theme.numerals) setNumerals(theme.numerals);   // null = no preference (see the i18n file)
}
```

Token helpers (`src/core/theme-tokens.ts`): `PALETTE_PRESETS`, `getElevationShadow`, `generateExportableCss`, `generateTailwindConfigSnippet`, `hexToRgb`, `isValidHex`, `normalizeHex`, `getContrastRatio`, `createCustomPalette`.

### Tailwind v4 preset (`src/styles/tailwind.css`)

```css
@custom-variant dark (&:where([data-theme="dark"], [data-theme="dark"] *));

@theme inline {
  --color-primary: var(--mud-palette-primary);
  --color-primary-hover: var(--mud-palette-primary-hover);
  --color-primary-contrast: var(--mud-palette-primary-contrast);
  --color-secondary: var(--mud-palette-secondary);
  --color-background: var(--mud-palette-background);
  --color-surface: var(--mud-palette-surface);
  --color-ink: var(--mud-palette-text-primary);
  --color-ink-muted: var(--mud-palette-text-secondary);
  --color-line: var(--mud-palette-lines-default);
  --color-divider: var(--mud-palette-divider);
  --color-info: var(--mud-palette-info);  /* success, warning, error alike */
  --radius-mud: var(--mud-default-borderradius);
  --radius-mud-input: var(--mud-input-borderradius);
}
```

A consuming app's stylesheet:

```css
@import "tailwindcss";
@import "mudtail/tailwind.css";
@source "../**/*.razor";              /* let Tailwind scan Razor markup */
```

### Layouts.Default stylesheet (`node-app/src/framework/main.css` → `wwwroot/css/main.min.css`)

```css
@layer theme, base, components, utilities;
@import "tailwindcss/theme.css" layer(theme);
@import "tailwindcss/utilities.css" layer(utilities);   /* no preflight: it would strip other modules' markup */
@import "mudtail/tailwind.css";
@import "mudtail/mudtail.css";                         /* UNLAYERED on purpose: the host's app.css is unlayered */
@import "./_shell.css";                                /* admin shell, only MudTail tokens; also remaps app.css vars */
@source "../../../**/*.razor";
```

The layout's CSS had never been loaded. It is now declared in `ModuleInfo.cs` and in the catalog seed. Databases that were already seeded need `css/main.min.css` added under the layout's Styles in Module Management.

### RTL API

```js
import { setDirection, getDirection, isRtl, toPhysicalSide } from 'mudtail';
setDirection('rtl', 'ar');      // sets dir + lang on <html>, raises mud-direction-changed
toPhysicalSide('start');        // 'right' under RTL
```

```scss
// pattern used in the partials
.thing { inset-inline-start: 0; transform: translateX(calc(-100% * var(--mud-dir))); }
[dir="rtl"] .chevron { transform: scaleX(-1); }   // never :dir(rtl)
```

- **Logical corners:** `mud-rounded-s` and `mud-rounded-e`.
- **Toasts** appear at the inline end: bottom-right in LTR, bottom-left in RTL. They take their colours from the theme.
- **Code never flips:** code panels, editors and JSON views stay `dir="ltr"` inside RTL pages.

### Grid (12 columns, logical, mirrors in RTL)

`mud-container` (capped at `--mud-container-max`: 1280px) › `mud-row` › `mud-col-{1..12}` and `mud-col-{sm|md|lg|xl}-{1..12}`. It was moved here from the old Layouts.Default `main.scss`.

### SCSS partials (`src/styles/`, entry `mudtail.scss`)

`_variables`, `_mixins`, `_typography`, `_elevation`, `_rounded`, `_grid`, `_buttons`, `_cards`, `_forms`, `_dialogs`, `_drawers`, `_tabs`, `_accordion`, `_appbar`, `_editorial`, `_sports`, `_gallery`, `_site`, `_stat-hero`, `_loading`, `_progress`, `_edit-form`, `_datatable`, `_tree`, `_dock`, `_image-editor`.

Each editorial partial starts with a comment showing the exact markup it expects.

### Per-section look

Set `--mud-accent` (kickers, rules, badges) and `--mud-font-headline` on any element, for example `<section style="--mud-accent:#16a34a">`. Use a serif headline font for arts sections.

### Typography for Arabic

For Arabic-script languages, the letter-spacing is reset (it breaks the joins between cursive letters) and fonts with Arabic glyphs are used (`_typography.scss`).

## 3. Bugs fixed and edge cases to avoid

- **`:dir(rtl)` is rewritten by Lightning CSS** into `:lang(ar, he, …)`, so it fails when `dir="rtl"` is set without a matching `lang`. Use `[dir="rtl"]`.
- **A layered `_shell.css` lost to the host's `app.css`.** Keep layout and MudTail CSS unlayered in the Blazor host.
- **Menu links in the layout:** a layered MudTail lost to the host's plain `a { color }` rule. This is fixed by loading it unlayered.
- **Drawer transform conflict:** a CSS transform transition animated the same property as GSAP, so it was removed.
- **Dropdown arrows pointed sideways in RTL.** They are now fixed with `[dir="rtl"]` flips.
- **The demo's `dark:` styles followed the OS theme.** The preset's `@custom-variant dark` fixes that.
- **Tailwind v3 config files are ignored by v4.** The old one in Layouts.Default was removed.
- **`app.css` `code` background** is a fixed light grey, so it stays light in dark mode (not fixed; see Pending).

## 4. Pending tasks and next steps

- [ ] Make the host `app.css` `code` background follow the theme in dark mode.
- [ ] Remind admins of already-seeded databases to add `css/main.min.css` to the Layouts.Default module's Styles.
- [ ] Keep token names stable. Add new tokens rather than renaming. Plugins add their own tokens as `--mud-<plugin>-*` (see the plugins file).
