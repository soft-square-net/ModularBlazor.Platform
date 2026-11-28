# MudTail: Editorial and Public-Site Components, Behaviours (`data-mud`) and the Stat Hero Card

> Standalone knowledge file covering the news, sport and art site building blocks: article cards and grids, ticker, live scores, match card, league table, masonry gallery and lightbox, mega-nav site shell, reading progress, scroll reveal, the stat hero card, the `autoInit` behaviour engine, and the Blazor `PublicLayout`.

## 1. Architectural decisions and business logic

- **Markup and CSS first.** Every editorial component is plain HTML with MudTail classes, so any Razor page renders it with **no JS interop**. Each SCSS partial starts with the exact markup it expects.
- **Interactivity comes from behaviours**, named in `data-mud="…"` (several can be listed, space-separated). One `autoInit(document.body)` call:
  - attaches the behaviours;
  - keeps watching the DOM with a MutationObserver, so elements Blazor renders later get attached and elements Blazor removes are disposed;
  - is already run by the Default layout's `module.js` for every module.
- **The golden rule for Blazor-owned markup:** behaviours never add or remove children of elements Blazor renders.
  - They only set styles and attributes they own: `aria-expanded`, `aria-pressed`, `data-open`, `data-state`, `data-enhanced`, `data-mud-revealed`, `data-value`, `data-done`.
  - They put their own overlays on `<body>`.
  - Razor must not render those attributes.
- **Reduced motion** is respected everywhere. The ticker becomes a scrollable strip, reveal content is never hidden, and stat bars are simply full.
- **The ticker has a screen-wide gap between loops.** This is deliberate: it avoids duplicating headlines inside Blazor-rendered markup.
- **CMS safety:** lightbox captions are inserted as plain text.
- **Late registration** (added with plugins): a behaviour registered after `autoInit` started also attaches to elements already on the page. Unregistering it disposes its live instances; replacing it re-attaches.

## 2. Working code and markup

### Component reference

| Component | Classes | Partial |
| --- | --- | --- |
| Article card | `mud-article` (+ `--lead`, `--row`, `--overlay`), parts `__media`, `__body`, `__title`, `__excerpt`; the title link covers the whole card | `_editorial.scss` |
| Kicker, meta, badges | `mud-kicker`, `mud-meta`, `mud-badge`, `mud-badge--live` | `_editorial.scss` |
| Grids | `mud-hero-grid` (first child is the 2×2 lead), `mud-card-grid` (auto-fill, `--mud-card-min`), `mud-split` (main + aside, `--mud-split-aside`) | `_editorial.scss` |
| Sections and lists | `mud-section` (`__header`, `__title`, `__more`), `mud-article-list` ("most read"), `mud-prose` | `_editorial.scss`, `_site.scss` |
| Ticker | `mud-ticker` (`__label`, `__viewport`, `__track`, optional `__toggle`) + `data-mud="ticker"` | `_sports.scss` |
| Live score strip | `mud-score-strip mud-scroller` › `mud-score-chip[data-status=live\|ht\|ft\|upcoming]`, `mud-score`, `mud-crest` + `data-mud="score-strip"` | `_sports.scss` |
| Match card | `mud-match[data-status]` with `__header`, `__teams`, `__team`, `__score` or `__kickoff`, `__events`, `__footer` | `_sports.scss` |
| League table | `mud-table-scroll` › `table.mud-league-table`; rows `data-zone="champions\|europe\|playoff\|relegation"`, `aria-current` for the followed team; `mud-form__result[data-result=W\|D\|L]`; `mud-zone-legend` | `_sports.scss` |
| Gallery | `mud-masonry` › `figure.mud-masonry__item` › `a[data-mud-lightbox-item]`, with `data-mud="lightbox"` on the gallery | `_gallery.scss` |
| Site shell | `mud-site`, `mud-skip-link`, `mud-reading-progress`, `mud-site-header`, `mud-topbar`, `mud-masthead`, `mud-logo`, `mud-icon-btn`, `mud-mega-nav` (`__list`, `__item`, `__link`, `__expander`, `__panel`, `__columns`, `__heading`, `__feature`), `mud-site-footer` | `_site.scss` |
| Stat hero | `mud-stat-hero` (`--dark`) › `mud-stat-card` (`--compact`) › `ol.mud-stat-bars` › `li.mud-stat-bar` (`is-highlight`) | `_stat-hero.scss` |

### Behaviours

| `data-mud` | What it does |
| --- | --- |
| `ticker` | GSAP marquee at `data-speed` px/s (default 70). Pauses on hover or focus; `__toggle` pauses it permanently. Runs the other way in RTL. Rebuilds when the headlines or the size change. |
| `score-strip` | When a `.mud-score` changes text (Blazor re-rendered a new score), the score flashes and pops. Works on match cards too. |
| `lightbox` | Full-screen viewer: Esc, arrow keys (mirrored in RTL), swipe, focus trap and restore. `openLightbox(items, index)` opens it directly. |
| `mega-nav` | Panels open on hover or with the expander. Esc, clicking outside or following a link closes them. Below 1024px the nav sits behind `[data-mud-nav-toggle][aria-controls=<nav id>]` and the panels act as an accordion. |
| `reading-progress` | Scales with scroll through `data-target` (re-queried, so it follows route changes), or through the whole page. |
| `theme-toggle` | Toggles dark mode and keeps `aria-pressed` in sync. |
| `password-toggle` | Show or hide a password (see the forms file). The field is hidden again when the behaviour is disposed. |
| `stat-bars` | Grows the bars in when the card scrolls into view. It only animates `--mud-stat-progress`. |

Scroll reveal: `data-mud-reveal="fade-up|fade|zoom|slide-start|slide-end"`, optional `data-mud-reveal-stagger="0.08"` and `data-mud-reveal-delay`. Content is hidden only once the script is running.

```js
import { autoInit, registerBehavior, unregisterBehavior, attachBehavior, behaviorNames } from 'mudtail';

const controller = autoInit(document.body);           // { refresh, dispose, detach(name) }
registerBehavior('my-thing', (el) => ({ dispose() {} })); // factory returns null when the markup does not fit
const handle = attachBehavior('ticker', element);    // one element, outside autoInit (Blazor lifecycle)
```

`autoInit` internals (`src/behaviors/autoInit.js`):
- `registry` is a `Map(name → factory)`.
- Each controller keeps `instances: Map(element → Map(name → instance))`.
- Removed elements are swept on a microtask.
- The MutationObserver watches `childList`, `subtree` and the `data-mud` / `data-mud-reveal` attributes.
- A `running` Set of controllers lets `registerBehavior` call `refresh()` on each, and `unregisterBehavior` call `detach(name)`.

### Stat hero card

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
          <span class="mud-stat-bar__fill"><span class="mud-stat-bar__icon" aria-hidden="true">…</span></span>
          <span class="mud-stat-bar__value">71%</span>
        </span>
      </li>
    </ol>
    <p class="mud-stat-card__source"><a href="…">View the full dataset</a></p>
  </figure>
</section>
```

- **Custom properties:** `--mud-stat-value`, `--mud-stat-max` (default 100), `--mud-stat-from` / `--mud-stat-to` (the highlight gradient, settable per bar), `--mud-stat-fill` and `--mud-stat-label-width`.
- **Layout:** labels share one **subgrid** column, as wide as the longest label, so the tracks line up. On phones each label sits above its bar.
- **JavaScript:** `createStatCard({ eyebrow, title, lead, caption, items: [{ label, value, icon, highlight, from, to, fill }], max, format, sort, dark, compact, source })`.
- **Blazor:** `create("statCard", host, options)`, or write the Razor markup and attach `behavior("stat-bars", el)`.
- **RTL:** it mirrors, and the gradient flips.
- **Demo data is fictional:** "The Daily Mud 71% / Regional dailies 48% / National papers 45% / Aggregators 35% / Tabloids 28%".

### Blazor public layout (`modules/client/Layouts.Default`)

- **`PublicLayout.razor`** sits next to the admin-style `DefaultLayout.razor`. A module's pages use it with `Layout = "public"` in their settings. It uses MudTail's `.mud-site` classes directly.
- **`PublicNavigation.cs`** builds the mega-menu from the existing module menu by URL: an item at `sports/football` goes into the panel of the item at `sports`.

```razor
@* Attach one behaviour to a component's own element and dispose it with the component *@
@implements IAsyncDisposable
<div class="mud-ticker" @ref="_ticker">…</div>
@code {
    ElementReference _ticker; IJSObjectReference? _mud, _behavior;
    protected override async Task OnAfterRenderAsync(bool first)
    {
        if (!first) return;
        _mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
        _behavior = await _mud.InvokeAsync<IJSObjectReference>("behavior", "ticker", _ticker); // may be null!
    }
    public async ValueTask DisposeAsync() { if (_behavior is not null) await _behavior.InvokeVoidAsync("dispose"); }
}
```

### Showcase

`demo/site.html` (`demo/site/main.js`, data in `demo/site/data.js`) is a fictional news, sport and culture front page that uses every component. It has RTL and "simulate a goal" controls, the stat hero under Sport, and an Animator slideshow.

## 3. Bugs fixed and edge cases to avoid

- The lightbox image was taller than the screen and pushed the caption off it.
- `#sport` anchor jumps hid the section under the sticky header (fixed with `:root:has(.mud-site-header) { scroll-padding-block-start: var(--mud-header-offset, 9.5rem); }`).
- The mega-menu dropdown arrows pointed sideways in RTL.
- The open mobile menu had a horizontal scrollbar.
- The footer logo was greyed out.
- The stat hero labels wrapped onto two lines. Fixed with the subgrid label column.
- `createStatCard` attached the behaviour twice. It no longer sets `data-mud` itself.
- **Plugin behaviours were frozen after a plugin was removed and reinstalled.** autoInit still held the old instance, and `refresh()` skipped the element because the name was "already attached". Fixed with `detach(name)` on unregister or replace.
- **`behavior()` returns `null`** when the markup doesn't fit. C# must check for null.
- The MudTail CSS must be **unlayered** in the Blazor host, or plain host rules like `a { color }` override the menu.

## 4. Pending tasks and next steps

- [ ] Automated DOM tests for the behaviours. They were only checked in the browser, with synthetic events and GSAP stepped by hand, because a hidden pane pauses animation.
- [ ] Run `PublicLayout` inside the real Blazor app. It was only tested in the static showcase and with a throwaway console project for `PublicNavigation`.
- [ ] Watch the ticker animation in a visible browser.
