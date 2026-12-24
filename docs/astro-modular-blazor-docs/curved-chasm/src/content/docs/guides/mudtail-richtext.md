---
title: Rich text editor plugin
description: "MudTail's ProseMirror rich text editor as a lazy-loaded plugin: levels, the image slot, plain forms and Blazor."
sidebar:
  order: 18
---

MudTail has one WYSIWYG editor, `MudRichText`, built on ProseMirror (`src/MudTail/src/richtext/`). The `richtext`
plugin wraps that same editor: one file with ProseMirror and its styles inside, downloaded only when a page loads it.
It writes clean HTML: its own tags, safe addresses, no styles or classes.

## Which one to use

| You are in | Use |
| --- | --- |
| A Blazor page | `MudTailRichText` (ModularBlazor.Abstractions). No plugin needed |
| JavaScript with a bundler, MudTail Lite | `MudRichText` from `mudtail/lite/richtext` with the `richtext` pack |
| Server-rendered markup, plain JavaScript, or you need images | The `richtext` plugin |

Do not mix the plugin with `create('richText')` or `MudTailRichText` on one page: ProseMirror is downloaded twice.

## Use the plugin

```js
import { use, createComponent } from 'mudtail';

const { default: richtext } = await import('mudtail/richtext');   // ProseMirror arrives here
use(richtext);
const editor = createComponent('rich-text', document.querySelector('#body'), {
  value: savedHtml, level: 'full', ariaLabel: 'Story body',
}, { change: (html) => preview(html) });
```

The built file is `dist/mudtail.richtext.js` (`npm run build:richtext`); `loadPlugin` can load it by URL.

### In a form

The behaviour turns a textarea into the editor and writes the HTML back to it, so a plain form posts it. Without
JavaScript the textarea stays. It needs `autoInit()`.

```html
<div data-mud="richtext" data-level="full">
  <textarea name="body" aria-label="Summary"></textarea>
</div>
```

Without a textarea, the element's own HTML is the value. Events are `richtext:change`, `richtext:ready` and
`richtext:pickimage` and `richtext:pickkeyword`; the element gets the handle as `el.mudRichText`. The `data-*` options are `level`,
`placeholder`, `aria-label`, `dir`, `min-height`, `max-height`, `readonly`, `images` and `image-picker`.

## Levels

| `level` | Toolbar and keys | Tags written |
| --- | --- | --- |
| `basic` | bold, italic, underline (Ctrl+U), line breaks (Shift+Enter) | `p br strong em u` |
| `full` (default) | also link (Ctrl+K), H2 to H4, lists, quote | also `a[href] h2 h3 h4 ul ol li blockquote` |
| `none` | read only | none |

- At `basic`, headings, lists, quotes and links already in the value stay; a change that would alter them is refused.
- Anything outside the set (spans, styles, scripts) is dropped and its text kept. A link keeps only a safe `href`
  (`http`, `https`, `mailto`, a site path or a fragment).
- The level helps the person typing. **The server's sanitizer is the security boundary.**

## Images

Off by default. `images: true` adds `<img src alt>` (`http`, `https` or a site path), asked in a small form. With
`imagePicker: true` the editor raises `pickimage` instead, and your media library answers:

```js
const editor = createComponent('rich-text', host, { images: true, imagePicker: true }, {
  pickimage: ({ requestId }) => openMediaLibrary().then((m) =>
    editor.completePick(requestId, m && { url: m.url, alt: m.alt })),
});
```

Content's server sanitizer drops images, so turn this on only for values stored by something that keeps them.

## Keyword links

A button (Ctrl+Shift+K, `full` level) that links the selected words to a keyword's page. The editor only asks: it raises
`pickkeyword` with the selected words, the host shows its keyword search, and `completePick` makes the link. `null`
changes nothing. When no words are selected, `text` is written as the link.

```js
const editor = createComponent('rich-text', host, { keywordPicker: true }, {
  pickkeyword: ({ requestId, text }) => searchKeywords(text).then((k) =>
    editor.completePick(requestId, k && { url: k.url, text: k.name })),
});
```

In Blazor, `MudTailRichText` does this by itself. It opens the dialog that provides `picker:keyword` (the Keywords
module's) with the words in its search (`PickerParameters.Search`), and links to `/tags/{id}` (`KeywordLinks.PathOf`).
The id stays when a keyword is renamed; Module.Site adds the language folder and goes on to the keyword's current
address. The button is not shown when no module offers the user such a dialog (Keywords is not installed, or the user
lacks `keywords.read`), below the `full` level, or with `KeywordLinks="false"`.

## Options, methods and events

| Options | Meaning |
| --- | --- |
| `value`, `level` | The HTML and what may be changed |
| `ariaLabel`, `placeholder`, `dir` | `dir` is `ltr`, `rtl` or `auto` (default; each block takes its own direction) |
| `minHeight`, `maxHeight`, `debounce`, `readOnly` | CSS lengths; milliseconds before `change` (default 300) |
| `images`, `imagePicker` | The image slot |
| `keywordPicker` | The keyword link button |

- **Methods:** `getValue`, `setValue`, `setLevel`, `setReadOnly`, `insertImage`, `completePick`, `flush` (sends a
  pending change now), `focus`, `dispose`.
- **Events:** `ready`, `change` (the HTML), `pickimage`, `pickkeyword`.
- **`getPlugin('richtext')`:** `create`, `sanitize(html, { images })` (needs a DOM), `levels`, `normalizeHref`,
  `isSafeHref`, `normalizeSrc`, `isSafeSrc`.
- **Keyboard:** Alt+F10 moves to the toolbar, Ctrl+K and Ctrl+Shift+K add a link and a keyword link, Ctrl+Alt+2/3/4 make headings, Ctrl+Shift+8 and 7 make lists. Texts
  follow the page's locale (English and Arabic).

## Blazor

The built-in component needs nothing extra:

```razor
<MudTailRichText @bind-Value="post.Body" Level="@rights.RichText" AriaLabel="Body" Placeholder="Write…" />
```

`Level` is `basic`, `full` (default) or `none`; anything else is read only. Without MudTail's runtime it shows a
textarea with the HTML. The component has no image option. For images, load the plugin file yourself (serve it from
your own `wwwroot`: `UI.MudTail` does not ship it), then `create("rich-text", …)` and handle `pickimage` in
`OnMudEvent`.

## Limits

- The plugin was not tried in a running Blazor app, and no NuGet package carries its file.
- A table editor, colours and fonts are not part of the tag set.

The demo page is **Components ▸ Plugins ▸ Rich text editor** (`npm run dev` in `src/MudTail`).
