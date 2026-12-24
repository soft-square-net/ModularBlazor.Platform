// Components ▸ Plugins ▸ Rich text: the WYSIWYG editor as a plugin. The plugin (and ProseMirror with it) is imported
// when an example first needs it, so the rest of the demo does not download it.
import { use, hasPlugin, createComponent, createMudButton, autoInit } from 'mudtail';
import { componentPage } from './page.js';
import sponsor from '../../video/ads/sponsor-wide.svg?url&no-inline';

let loading = null;
const ensure = () => (loading ??= import('mudtail/richtext').then((m) => { if (!hasPlugin('richtext')) use(m.default); }));

/** Runs `build` once the plugin is in, unless the page was left first. build returns a disposer. */
const whenReady = (el, build) => {
  let disposed = false;
  let dispose = null;
  el.textContent = 'Loading the editor…';
  ensure().then(() => {
    if (disposed) return;
    el.textContent = '';
    dispose = build(el);
  }).catch((error) => {
    console.error(error);
    el.textContent = 'The editor could not be loaded.';
  });
  return () => { disposed = true; dispose?.(); };
};

const EN = '<h2>Cup final goes to penalties</h2><p>After <strong>120 minutes</strong> and a late equaliser, the teams could not be separated. <em>Harbour City</em> held their nerve.</p><ul><li>Score after extra time: 2–2</li><li>Penalties: 4–3</li></ul><blockquote><p>“We never stopped believing.”</p></blockquote><p>Read the <a href="/match-report">full match report</a>.</p>';
const AR = '<h2>النهائي يُحسم بركلات الترجيح</h2><p>بعد <strong>١٢٠ دقيقة</strong> وهدف تعادل متأخر، لم يتمكن الفريقان من الحسم.</p><ul><li>النتيجة بعد الوقت الإضافي: ٢–٢</li><li>ركلات الترجيح: ٤–٣</li></ul><blockquote><p>«لم نفقد الأمل أبدًا».</p></blockquote><p>Mixed text: the team’s <u>captain</u> said so.</p>';

const note = () => {
  const p = document.createElement('p');
  p.className = 'cp-tree-log';
  p.setAttribute('role', 'status');
  return p;
};

/** The editor, and beside it what it writes: the HTML, and that HTML rendered. */
function editorWithPreview(options) {
  return (el) => whenReady(el, (box) => {
    const host = document.createElement('div');
    const source = document.createElement('pre');
    source.className = 'cp-tree-log rt-demo__source';
    source.setAttribute('aria-label', 'HTML output');
    source.setAttribute('data-no-i18n', '');
    const rendered = document.createElement('div');
    rendered.className = 'rt-demo__rendered';
    rendered.setAttribute('aria-label', 'Rendered output');
    rendered.setAttribute('data-no-i18n', '');
    rendered.dir = 'auto'; // English output stays left to right on an Arabic page
    const show = (html) => {
      source.textContent = html || '(empty)';
      rendered.innerHTML = html; // the editor's own output: its tag set and safe addresses only
    };
    const editor = createComponent('rich-text', host, { debounce: 150, ...options }, (name, payload) => { if (name === 'change') show(payload); });
    show(editor.getValue());
    box.append(host, source, rendered);
    return () => editor.dispose();
  });
}

export const RICHTEXT_PAGE = {
  id: 'richtext', label: 'Rich text editor', icon: 'edit',
  render: () => componentPage({
    title: 'Rich text editor', trail: ['Components', 'Plugins'], kinds: ['Plugin', 'JS', 'Behaviour', 'Blazor'],
    lead: 'A WYSIWYG editor on ProseMirror, as a plugin: <strong>rich-text</strong> has bold, italic, underline, headings, bulleted and numbered lists, quotes, links, undo and redo, an optional image slot, and works right to left. It writes clean HTML: its own tags only, safe addresses, no styles or classes. The plugin file is downloaded the first time a page asks for it.',
    examples: [
      {
        title: 'Editor and its output',
        description: 'Type, paste from another page or a word processor, or use the keys: Ctrl+B / I / U, Ctrl+K (link), Ctrl+Alt+2/3/4 (headings), Ctrl+Shift+8 / 7 (lists), Ctrl+Z / Ctrl+Y, Alt+F10 (toolbar). Below the editor: the HTML it writes, then that HTML rendered.',
        mount: editorWithPreview({ value: EN, level: 'full', ariaLabel: 'Story body', images: true, placeholder: 'Write the story…' }),
        code: `const { default: richtext } = await import('mudtail/richtext');   // ProseMirror arrives here
          use(richtext);
          const editor = createComponent('rich-text', document.querySelector('#body'), {
            value: savedHtml, level: 'full', ariaLabel: 'Story body', images: true,
          }, { change: (html) => preview(html) });
          // editor.getValue(), .setValue(html), .setLevel('basic'), .insertImage(url, alt), .dispose()`,
      },
      {
        title: 'Arabic, right to left',
        description: 'With <code>dir: \'rtl\'</code> the text runs right to left, and the toolbar and its arrow keys mirror with the page direction. Each block also takes its own direction, so an English line inside Arabic text reads correctly. Switch the demo to Arabic to see the toolbar mirrored with Arabic labels.',
        mount: (el) => {
          el.setAttribute('dir', 'rtl');
          el.setAttribute('lang', 'ar');
          return editorWithPreview({ value: AR, level: 'full', ariaLabel: 'نص الخبر', dir: 'rtl', placeholder: 'اكتب الخبر…' })(el);
        },
        code: `createComponent('rich-text', host, { value: savedHtml, dir: 'rtl', ariaLabel: 'نص الخبر' });
          // <div dir="rtl" lang="ar"> around it, or setLocale('ar'), mirrors the toolbar`,
      },
      {
        title: 'Image slot',
        description: 'With <code>images: true</code> the toolbar has an image button that asks for an address and a description. With <code>imagePicker: true</code> it raises <code>pickimage</code> instead, so the host opens its media library and answers with <code>completePick</code>. Only <code>http(s)</code> addresses and paths on the site are taken. <strong>Images are off by default</strong>: Content\'s rich text has no images and its server sanitizer drops them.',
        mount: (el) => whenReady(el, (box) => {
          const host = document.createElement('div');
          const out = note();
          const editor = createComponent('rich-text', host, { value: '<p>Put the caret here and pick a photo. </p>', ariaLabel: 'Caption', images: true, imagePicker: true }, (name, payload) => {
            if (name === 'change') out.textContent = payload;
            if (name === 'pickimage') editor.completePick(payload.requestId, { url: new URL(sponsor, location.href).pathname, alt: 'Sponsor banner' });
          });
          out.textContent = 'The image button stands in for a media library: it inserts a sample banner.';
          box.append(host, out);
          return () => editor.dispose();
        }),
        code: `const editor = createComponent('rich-text', host, { images: true, imagePicker: true }, {
            pickimage: ({ requestId }) => openMediaLibrary().then((m) =>
              editor.completePick(requestId, m && { url: m.url, alt: m.alt })),
          });`,
      },
      {
        title: 'Keyword links',
        description: 'With <code>keywordPicker: true</code> the toolbar has a keyword link button (Ctrl+Shift+K). It raises <code>pickkeyword</code> with the selected words, so the host opens its keyword search on them and answers with <code>completePick</code>: the words become a link to the keyword\'s page. An answer of <code>null</code> changes nothing. With no words selected, the keyword\'s name is written as the link.',
        mount: (el) => whenReady(el, (box) => {
          const host = document.createElement('div');
          const out = note();
          const editor = createComponent('rich-text', host, { value: '<p>The ferry leaves from Alexandria at noon.</p>', ariaLabel: 'Story', keywordPicker: true }, (name, payload) => {
            if (name === 'change') out.textContent = payload;
            if (name === 'pickkeyword') editor.completePick(payload.requestId, { url: '/tags/12', text: payload.text || 'Alexandria' });
          });
          out.textContent = 'The button stands in for a keyword search: it links the words to a sample keyword.';
          box.append(host, out);
          return () => editor.dispose();
        }),
        code: `const editor = createComponent('rich-text', host, { keywordPicker: true }, {
            pickkeyword: ({ requestId, text }) => searchKeywords(text).then((k) =>
              editor.completePick(requestId, k && { url: k.url, text: k.name })),
          });`,
      },
      {
        title: 'Basic level and read only',
        description: '<code>level: \'basic\'</code> offers bold, italic, underline and line breaks, and refuses a change that would alter headings, lists, quotes or links already in the value. <code>level: \'none\'</code> (or <code>readOnly</code>) shows it without a toolbar.',
        mount: (el) => whenReady(el, (box) => {
          const basic = document.createElement('div');
          const none = document.createElement('div');
          const a = createComponent('rich-text', basic, { value: EN, level: 'basic', ariaLabel: 'Body (basic)', maxHeight: '12em' });
          const b = createComponent('rich-text', none, { value: '<p>This text is <strong>read only</strong>.</p>', level: 'none', ariaLabel: 'Body (read only)', minHeight: '3em' });
          box.append(basic, none);
          return () => { a.dispose(); b.dispose(); };
        }),
        code: `createComponent('rich-text', host, { value, level: 'basic' });
          createComponent('rich-text', other, { value, level: 'none' });`,
      },
      {
        title: 'Markup and forms',
        description: 'The <code>data-mud="richtext"</code> behaviour turns a textarea into the editor and writes the HTML back to it, so a plain form posts it. Without JavaScript the textarea stays.',
        mount: (el) => whenReady(el, (box) => {
          box.innerHTML = `<form>
              <div data-mud="richtext" data-level="full" data-min-height="6em">
                <textarea name="body" aria-label="Summary">&lt;p&gt;A short &lt;strong&gt;summary&lt;/strong&gt;.&lt;/p&gt;</textarea>
              </div>
            </form>`;
          const out = note();
          out.setAttribute('data-no-i18n', '');
          const form = box.querySelector('form');
          const submit = createMudButton({ text: 'Submit', variant: 'outlined', size: 'small' });
          submit.type = 'submit';
          form.append(submit);
          form.addEventListener('submit', (e) => { e.preventDefault(); out.textContent = `body = ${new FormData(form).get('body')}`; });
          box.append(out);
          const behaviours = autoInit(box);
          return () => behaviours.dispose();
        }),
        code: `<div data-mud="richtext" data-level="full">
            <textarea name="body" aria-label="Summary"><p>A short <strong>summary</strong>.</p></textarea>
          </div>`,
        language: 'HTML / Razor',
      },
      {
        title: 'Blazor',
        description: 'Load the plugin once, then create the component. <code>MudTailRichText</code> (ModularBlazor.Abstractions) and <code>create(\'richText\', …)</code> use the same editor built into MudTail and need no plugin; use one or the other on a page, or ProseMirror is downloaded twice.',
        code: `var mud = await JS.InvokeAsync<IJSObjectReference>("moduleHost.get", "Layouts.Default");
          await mud.InvokeAsync<JsonElement>("loadPlugin", "./_content/MudTail/mudtail.richtext.js");
          editor = await mud.InvokeAsync<IJSObjectReference>("create", "rich-text", host,
              new { value = Body, level = "full", images = true, imagePicker = true },
              DotNetObjectReference.Create(this));

          [JSInvokable] public Task OnMudEvent(string name, JsonElement payload) { /* "change", "pickimage", "ready" */ return Task.CompletedTask; }`,
        language: 'Razor',
      },
    ],
    api: [
      { title: 'rich-text options', rows: [
        ['value, level', 'The HTML to edit; <code>full</code> (default), <code>basic</code>, <code>none</code>.'],
        ['ariaLabel, placeholder, dir', 'The text\'s name, its placeholder, <code>ltr</code> | <code>rtl</code> | <code>auto</code> (default).'],
        ['minHeight, maxHeight, debounce, readOnly', 'CSS lengths; milliseconds before <code>change</code> (300).'],
        ['images, imagePicker', 'The image slot (off); <code>pickimage</code> instead of the built-in address form.'],
        ['keywordPicker', 'The keyword link button (off); it raises <code>pickkeyword</code>.'],
      ] },
      { title: 'Methods and events', rows: [
        ['getValue(), setValue(html), setLevel(level), setReadOnly(bool)', 'The value and what may change.'],
        ['insertImage(url, alt), completePick(requestId, picked)', 'The image slot; <code>completePick</code> also answers <code>pickkeyword</code>.'],
        ['flush(), focus(), dispose()', '<code>flush</code> sends a pending <code>change</code> now.'],
        ['events', '<code>ready</code>, <code>change</code> (the HTML), <code>pickimage</code> (<code>{ requestId }</code>), <code>pickkeyword</code> (<code>{ requestId, text }</code>).'],
      ] },
      { title: "getPlugin('richtext')", rows: [
        ['create(host, options, onEvent)', 'An editor, also from Blazor with a <code>DotNetObjectReference</code>.'],
        ['sanitize(html, { images })', 'The HTML as the editor would write it. It does not replace the server\'s sanitizer.'],
        ['levels, normalizeHref, isSafeHref, normalizeSrc, isSafeSrc', 'The tag sets and the address rules.'],
      ] },
    ],
  }),
};
