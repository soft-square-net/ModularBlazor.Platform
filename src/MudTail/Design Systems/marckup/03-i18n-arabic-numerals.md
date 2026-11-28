# MudTail: Internationalisation (i18n), Arabic, RTL Switching and Numerals

> Standalone knowledge file for the multi-language feature: the library's `t()` / locale / formatting API, the shipped Arabic pack, the optional Arabic-Indic digits, and the demo's English-keyed localizer that translates every demo page into Arabic.

## 1. Architectural decisions and business logic

There are two separate pieces:

1. **A real i18n feature in the library** (`src/core/i18n.js`). It works in any app, and every built-in MudTail text goes through it: the data table, dock menus, lightbox, ticker, pager, password and theme toggles, autocomplete, dialogs, EditForm, tree, image editor and countdown.
2. **The demo in Arabic.** The demo's pages are long English HTML templates with more than a thousand inline strings. Rewriting them to call `t()` would touch almost every line. Instead, `demo/i18n` uses a **catalog keyed by the English source text** and translates rendered views as they appear (MutationObserver). It translates **whole sentences**, inline `<code>` included, so Arabic word order stays natural. Code samples and editors are never translated.

### Rules

- **Lookup chain:** exact locale (`ar-EG`), then its language (`ar`), then the fallback (`en`), then the `defaultText` argument, then the key.
- **Messages:** a string with `{placeholders}`, an object of plural forms chosen with `Intl.PluralRules` (Arabic uses all six: `zero`, `one`, `two`, `few`, `many`, `other`), or a function `(params) => string`.
- **Plural vs digits:** plural rules follow the **language the message was found in**, while digits follow the **page**. An English fallback message under `ar-EG` uses English plural rules and `ar-EG`'s digits.
- **`setLocale` also sets the direction:** it sets `<html lang>`, sets `dir` from the language (`ar, he, fa, ur, ps, sd, ug, yi, dv, ku, ckb, syr` are RTL), and raises `mud-locale-changed` with `{ locale, dir, numerals }`. All RTL styling then applies automatically.
- **Numerals are optional and opt-in.** By default, digits follow the browser's default for the language (Western 1 2 3 for Arabic).
  - Values are `'auto'`, `'latn'`, `'arab'` (١ ٢ ٣ with the separators ٬ ٫) and `'arabext'` (۱ ۲ ۳, for Persian and Urdu).
  - It can be set from `setLocale(…, { numerals })`, `setNumerals()` or the theme (`updateTheme({ numerals })`).
  - The **theme default is `null`** (no preference), so a saved theme never overrides an explicit `setLocale` choice.
- **Blazor pages' own text** stays with .NET localization (`IStringLocalizer`). MudTail's `t` and `translateElement` are for text built in JavaScript.
- **Arabic typography:** letter-spacing is reset and Arabic-capable fonts are used.

## 2. Working code

### Library API

```js
import { setLocale, t, addMessages, formatNumber, formatDate, formatRelativeTime, onLocaleChange,
         setNumerals, getNumerals, intlLocale, localizeDigits, translateElement, preferredLocale } from 'mudtail';

setLocale('ar', { persist: true });          // <html lang="ar" dir="rtl">; storage key "mud_locale"
setLocale('ar', { numerals: 'arab' });       // also pick the digits
addMessages('ar', {
  'cart.title': 'السلة',
  'cart.items': { zero: 'السلة فارغة', one: 'عنصر واحد', two: 'عنصران', few: '{count} عناصر', many: '{count} عنصرًا', other: '{count} عنصر' },
});
t('cart.items', { count: 3 }, '{count} items');  // "3 عناصر" (or "٣ عناصر" with numerals 'arab')
formatNumber(1234.5);                             // 'ar' + 'arab' → "١٬٢٣٤٫٥"
intlLocale();                                     // "ar-u-nu-arab": pass to your own Intl formatters
localizeDigits('Page 25');                        // "Page ٢٥"
```

### Core implementation (`src/core/i18n.js`)

```js
export function t(key, params = {}, defaultText = undefined) {
  const chain = [current, current.split('-')[0], fallbackLocale];
  // Plural forms follow the language the message is written in; digits follow the page.
  let source = chain.find((loc) => catalogs.get(loc)?.[key] !== undefined);
  let message = source ? catalogs.get(source)[key] : undefined;
  if (message === undefined) { message = defaultText ?? key; source = fallbackLocale; }
  return render(message, params, source);
}

function render(message, params, locale) {
  let text = message;
  if (typeof message === 'function') text = message(params);
  else if (message && typeof message === 'object') {
    const count = Number(params.count ?? 0);
    const form = count === 0 && message.zero !== undefined ? 'zero' : new Intl.PluralRules(locale).select(count);
    text = message[form] ?? message.other ?? '';
  }
  const show = (v) => (typeof v === 'number' && Number.isFinite(v) ? new Intl.NumberFormat(intlLocale()).format(v) : String(v));
  return String(text).replace(/\{(\w+)\}/g, (m, name) => (params[name] === undefined ? m : show(params[name])));
}

export function intlLocale(locale = current) {
  return numberingSystem === 'auto' ? locale : `${locale}-u-nu-${numberingSystem}`;
}

export function localizeDigits(text) {
  if (numberingSystem === 'auto' || numberingSystem === 'latn') return String(text);
  const zero = numberingSystem === 'arab' ? 0x0660 : 0x06f0;
  return String(text).replace(/[0-9]/g, (d) => String.fromCharCode(zero + Number(d)));
}
```

The theme hook (`src/core/theme.js`) is `if (theme.numerals) setNumerals(theme.numerals);` inside `applyTheme`.

### Markup translation (works for Razor HTML too)

```html
<button data-i18n="cart.title">Cart</button>
<input data-i18n-attr="placeholder:search.placeholder;aria-label:search.label" placeholder="Search…">
<p data-i18n-html="promo.text">Free <strong>delivery</strong></p>       <!-- trusted markup only -->
<span data-i18n="cart.items" data-i18n-params='{"count":3}'>3 items</span>
<script> translateElement(document.body); </script>
```

The element's own English content is the default. The original is stored in `data-i18n-default*`, so switching back works.

### Arabic pack and adding a language

`src/locales/ar.js` holds every library key (`datatable.*`, `dock.*`, `imageEditor.*`, `tree.*`, …). It is registered automatically in `index.js` with `registerMessages('ar', arabic)`. To add a language, copy `ar.js`, translate it, and call `addMessages('<code>', pack)`.

### From Blazor

```csharp
await mud.InvokeVoidAsync("init", new { locale = CultureInfo.CurrentUICulture.Name, numerals = "arab" });
_localeObs = await mud.InvokeAsync<IJSObjectReference>("observeLocale", DotNetObjectReference.Create(this));
// OnMudEvent("locale", { locale, dir, numerals })
```

### Demo localizer (`demo/i18n/`)

- **`localize.js`:**
  - `addDemoMessages(locale, { messages, patterns })` and `localizeTree(root)` (a MutationObserver translates views as they render).
  - `startDemoI18n()`, `switchDemoLocale(code)` and `languageButton()` (the العربية / English switch in the app bar and on the public site).
  - `missingUnits()`, exposed as **`window.__i18nMissing()`**: run it in the console to list untranslated text on the current page.
- **Skipped selectors:** `pre, code, kbd, script, style, svg, textarea, [data-no-i18n], .ide-editor, .ide-log, …`.
- **Catalog** `demo/i18n/ar/*.js`, one file per area: `shell`, `ide`, `components`, `forms`, `site`, `feedback`, `tree`, `statHero`, `imageEditor`, `plugins`, `countdown`. They are registered in `ar/index.js` (later parts win on duplicates). Each exports `{ messages, patterns? }`.
- **Keys:** the exact rendered English HTML of a unit, entities included (`&gt;`, `&lt;`). For dynamic texts the demo uses `t('demo.xxx', params, 'English default')` keys.
- **Static digits:** `withDigits()` converts digit runs in localized static text when numerals are `'arab'`, but leaves codes such as "P99" and "v22.14" alone.
- **Theme Studio:** a **Digits** picker (Auto / Western 1 2 3 / Arabic-Indic ١ ٢ ٣) calls `updateTheme({ numerals })`. `demo/main.js` re-renders the view when `mud-locale-changed` reports a numerals change.
- **IDE layout storage:** the saved IDE dock layout uses a **per-locale storage key**, so switching language doesn't bring back panel titles in the other language.

## 3. Bugs fixed and edge cases to avoid

- **Frozen page (infinite loop):** identity translations ("GitHub" → "GitHub") wrote the same text back, which retriggered the MutationObserver. Only write text, attributes or HTML when the value actually changes.
- **Mixed-language labels** ("إغلاق Toolbox"): the IDE's panel names and the table captions were combined from translated and untranslated parts. Translate at the source with `t()`, not by post-processing the DOM.
- **Coverage-check false positives:**
  - Arabic text containing Latin product names was flagged. Skip keys that contain Arabic letters.
  - The code-like filter dropped prose that contained code. Apply it only to non-HTML units.
  - The `.cp-code` skip hid the code-sample headers. Skip only `pre` and `code`.
- **Concurrent extraction loops** after a timed-out script: reload the page, then do a single background run that stores its result in `sessionStorage`.
- **Translation values flagged as missing:** a value made of Latin text plus an RLM mark (`'Blazor ‏(mudtail.blazor.js)'`) was itself reported as untranslated. Give it Arabic words.
- **Theme numerals default `'auto'`** overrode an explicit `setLocale` numerals choice. The default is now `null`.
- **The `ar-EG` test** expected `'2 items'`, but `auto` for `ar-EG` correctly yields `'٢ items'`. The test was updated.
- **`formatBytes` in the image editor** produced Arabic digits from the machine's locale. It now uses plain digits by default.
- **Don't permanently change the user's demo locale** while testing (`localStorage.mud_locale`). Put it back afterwards.

## 4. Pending tasks and next steps

- [ ] Get a native-speaker review of the Arabic translations (library pack and demo catalog).
- [ ] More languages (copy `ar.js`).
- [ ] Every new demo page needs an `ar/<page>.js`, registered in `ar/index.js`. Verify it with `__i18nMissing()` returning `[]`.
